using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Monsajem_Incs.Serialization;

namespace Monsajem_Incs.HttpService.NewHttpService
{
    /// <summary>
    /// HTTP page host with one persistent WebSocket channel per browser page.
    /// HTTP is used for the initial document and WebSocket carries application
    /// requests, responses, scripts, continuations and file uploads.
    /// </summary>
    public sealed class Service : Responsor, IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly CancellationTokenSource _shutdown = new();
        private readonly ConcurrentDictionary<string, RequestContext> _waitingHttp =
            new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, WebSocketClientSession> _sessions =
            new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, DateTimeOffset> _issuedTickets =
            new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, RegisteredBrowserAction> _remoteActions =
            new(StringComparer.Ordinal);
        private Task? _acceptLoop;

        private sealed record RegisteredBrowserAction(string BrowserTicket, Action Action);
        private int _started;
        private bool _debugConsole;

        public ServiceOptions Options { get; }
        public HttpListener MyService => _listener;
        public event Action<Exception>? Error;

        public Service(string Prefixe, Action Way, Action Service,
            ServiceOptions? Options = null) : base(Way, Service)
        {
            this.Options = Options ?? new ServiceOptions();
            ValidateOptions(this.Options);
            _listener.Prefixes.Add(Prefixe);
            _listener.AuthenticationSchemes = this.Options.AuthenticationSchemes;
            RegisterSystemRoutes();
        }

        public Service(string Prefixe, Action Service,
            ServiceOptions? Options = null) : this(Prefixe, null, Service, Options)
        {
        }

        private static void ValidateOptions(ServiceOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.WebSocketPath) ||
                !options.WebSocketPath.StartsWith("/", StringComparison.Ordinal))
                throw new ArgumentException("WebSocketPath must be an absolute path.", nameof(options));
            if (options.MaxMessageBytes < 1024)
                throw new ArgumentOutOfRangeException(nameof(options.MaxMessageBytes));
            if (options.RequestTimeout <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(options.RequestTimeout));
            if (options.BrowserTicketLifetime <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(options.BrowserTicketLifetime));
        }

        public void Start(bool DebugConsole = false)
        {
            if (Interlocked.CompareExchange(ref _started, 1, 0) != 0)
                throw new InvalidOperationException("The service can only be started once.");

            _debugConsole = DebugConsole;
            _listener.Start();
            _acceptLoop = AcceptLoopAsync(_shutdown.Token);
        }

        public async Task StartAsync(CancellationToken CancellationToken = default)
        {
            Start();
            using var registration = CancellationToken.Register(Stop);
            if (_acceptLoop != null)
                await _acceptLoop.ConfigureAwait(false);
        }

        public void Stop()
        {
            if (Interlocked.CompareExchange(ref _started, 2, 1) != 1)
                return;

            _shutdown.Cancel();
            _issuedTickets.Clear();
            _waitingHttp.Clear();
            _remoteActions.Clear();
            try { _listener.Stop(); } catch { }
            foreach (var session in _sessions.Values)
                _ = session.CloseAsync();
        }

        public void Dispose()
        {
            Stop();
            _listener.Close();
            _shutdown.Dispose();
        }

        private async Task AcceptLoopAsync(CancellationToken CancellationToken)
        {
            while (!CancellationToken.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync()
                        .WaitAsync(CancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { break; }
                catch (HttpListenerException) when (CancellationToken.IsCancellationRequested) { break; }
                catch (ObjectDisposedException) { break; }

                var path = context.Request.Url?.AbsolutePath ?? "/";
                if (string.Equals(path.TrimEnd('/'), Options.WebSocketPath.TrimEnd('/'),
                    StringComparison.OrdinalIgnoreCase))
                {
                    _ = AcceptWebSocketAsync(context, CancellationToken);
                }
                else
                {
                    _ = ProcessHttpRequestAsync(context, CancellationToken);
                }
            }
        }

        private async Task AcceptWebSocketAsync(
            HttpListenerContext context, CancellationToken CancellationToken)
        {
            if (!context.Request.IsWebSocketRequest)
            {
                await WriteHttpErrorAsync(context, (int)HttpStatusCode.BadRequest,
                    "This endpoint requires a WebSocket upgrade.").ConfigureAwait(false);
                return;
            }

            var ticket = context.Request.QueryString["ticket"];
            if (Options.InjectBrowserClient)
            {
                if (string.IsNullOrWhiteSpace(ticket) ||
                    !_issuedTickets.TryGetValue(ticket, out var expiresAt) ||
                    expiresAt <= DateTimeOffset.UtcNow)
                {
                    await WriteHttpErrorAsync(context, (int)HttpStatusCode.Unauthorized,
                        "The WebSocket page ticket is missing or expired.").ConfigureAwait(false);
                    return;
                }
            }

            try
            {
                var accepted = await context.AcceptWebSocketAsync(
                    null, 16 * 1024, Options.KeepAliveInterval).ConfigureAwait(false);

                var baseUri = context.Request.Url == null
                    ? null
                    : new Uri(context.Request.Url.GetLeftPart(UriPartial.Authority) + "/");
                var session = new WebSocketClientSession(
                    this, accepted.WebSocket, Options.MaxMessageBytes,
                    Options.RequestTimeout, baseUri,
                    context.Request.RemoteEndPoint?.Address.ToString(),
                    context.User?.Identity?.Name, ticket);

                _sessions[session.Id] = session;

                if (!string.IsNullOrEmpty(ticket))
                    RenewTicket(ticket);

                if (!string.IsNullOrEmpty(ticket) &&
                    _waitingHttp.TryGetValue(ticket, out var initialRequest))
                {
                    initialRequest.Session = session;
                    initialRequest.SessionReady.TrySetResult(session);
                }

                await session.RunAsync(CancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                ReportError(ex);
                try { context.Response.Abort(); } catch { }
            }
        }

        private async Task ProcessHttpRequestAsync(
            HttpListenerContext httpContext, CancellationToken CancellationToken)
        {
            var path = httpContext.Request.Url?.PathAndQuery ?? "/";
            var context = new RequestContext(this, path, Guid.NewGuid().ToString("N"))
            {
                HttpContext = httpContext,
                RemoteAddress = httpContext.Request.RemoteEndPoint?.Address.ToString(),
                IdentityName = httpContext.User?.Identity?.Name,
                Method = httpContext.Request.HttpMethod,
                CancellationToken = CancellationToken
            };

            if (Options.InjectBrowserClient &&
                httpContext.Request.HttpMethod != "HEAD")
            {
                PruneExpiredTickets();
                context.BrowserTicket = Guid.NewGuid().ToString("N");
                _issuedTickets[context.BrowserTicket] =
                    DateTimeOffset.UtcNow.Add(Options.BrowserTicketLifetime);
                _waitingHttp[context.BrowserTicket] = context;
            }

            try
            {
                if (httpContext.Request.HasEntityBody)
                {
                    using var body = new MemoryStream();
                    await httpContext.Request.InputStream.CopyToAsync(body, CancellationToken)
                        .ConfigureAwait(false);
                    context.Payload = Encoding.UTF8.GetString(body.ToArray());
                }

                Request.Enter(context);
                var previousSender = JavaScript.js.SendJS;
                var previousFunction = JavaScript.js.CurrentFunction;
                var previousDeclared = JavaScript.js.Declared;
                JavaScript.js.SendJS = Request.SendScript;
                JavaScript.js.CurrentFunction = null;
                JavaScript.js.Declared = 0;

                try
                {
                    try
                    {
                        Dispatch(context);
                    }
                    catch (RequestClosedException)
                    {
                    }
                    catch (Exception ex)
                    {
                        HandleException(context, ex);
                    }
                }
                finally
                {
                    try
                    {
                        Request.FlushScript();
                        Request.FinalizeHttpResponse(context);
                    }
                    finally
                    {
                        JavaScript.js.SendJS = previousSender;
                        JavaScript.js.CurrentFunction = previousFunction;
                        JavaScript.js.Declared = previousDeclared;
                        Request.Exit();
                    }
                }
            }
            catch (Exception ex)
            {
                ReportError(ex);
                try
                {
                    if (context.IsStreamingHttpResponse)
                        httpContext.Response.Abort();
                    else
                        await WriteHttpErrorAsync(httpContext,
                            ex is UnauthorizedAccessException
                                ? (int)HttpStatusCode.Forbidden
                                : (int)HttpStatusCode.InternalServerError,
                            _debugConsole ? ex.ToString() : "The request could not be completed.")
                            .ConfigureAwait(false);
                }
                catch { try { httpContext.Response.Abort(); } catch { } }
            }
            finally
            {
                if (context.BrowserTicket != null)
                    _waitingHttp.TryRemove(context.BrowserTicket, out _);
            }
        }

        internal string RegisterRemoteAction(string browserTicket, Action action)
        {
            if (string.IsNullOrWhiteSpace(browserTicket))
                throw new ArgumentException("A browser page ticket is required.", nameof(browserTicket));
            if (action == null)
                throw new ArgumentNullException(nameof(action));
            if (!_issuedTickets.ContainsKey(browserTicket))
                throw new InvalidOperationException("The browser page ticket is missing or expired.");

            string actionId;
            do
            {
                actionId = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            }
            while (!_remoteActions.TryAdd(
                actionId, new RegisteredBrowserAction(browserTicket, action)));

            return actionId;
        }

        private void InvokeRegisteredRemoteAction(string actionId)
        {
            if (!_remoteActions.TryGetValue(actionId, out var registered))
                throw new RemoteDelegateAuthorizationException(
                    "The browser action token is invalid or has expired.");

            var browserTicket = Request.BrowserTicket;
            if (string.IsNullOrEmpty(browserTicket) ||
                !_issuedTickets.TryGetValue(browserTicket, out var expiresAt) ||
                expiresAt <= DateTimeOffset.UtcNow)
                throw new RemoteDelegateAuthorizationException(
                    "The browser action requires a valid, unexpired WebSocket page session.");

            var expected = Encoding.UTF8.GetBytes(registered.BrowserTicket);
            var actual = Encoding.UTF8.GetBytes(browserTicket);
            if (!CryptographicOperations.FixedTimeEquals(expected, actual))
                throw new RemoteDelegateAuthorizationException(
                    "The browser action belongs to a different page session.");

            registered.Action();
        }

        internal RequestContext CreateWebSocketRequest(
            WebSocketClientSession session, string requestId, string path,
            string method, string payload, UploadedFile[] files)
        {
            var context = new RequestContext(this, path, requestId)
            {
                Session = session,
                BrowserTicket = session.TicketId,
                BaseUri = session.BaseUri,
                RemoteAddress = session.RemoteAddress,
                IdentityName = session.IdentityName,
                Method = method,
                Payload = payload,
                UploadedFiles = files,
                Files = files.Select(file => new Monsajem_Incs.HttpService.FileData
                {
                    Name = file.FileName,
                    Data = file.Data
                }).ToArray(),
                CancellationToken = session.ClosedToken
            };
            context.SessionReady.TrySetResult(session);
            return context;
        }

        internal void ExecuteWebSocketRequest(RequestContext context)
        {
            _ = Task.Run(() =>
            {
                Request.Enter(context);
                var previousSender = JavaScript.js.SendJS;
                var previousFunction = JavaScript.js.CurrentFunction;
                var previousDeclared = JavaScript.js.Declared;
                JavaScript.js.SendJS = Request.SendScript;
                JavaScript.js.CurrentFunction = null;
                JavaScript.js.Declared = 0;

                try
                {
                    Dispatch(context);
                }
                catch (RequestClosedException)
                {
                }
                catch (Exception ex)
                {
                    HandleException(context, ex);
                }
                finally
                {
                    try
                    {
                        Request.FlushScript();
                        context.Session?.CompleteRequestAsync(context).GetAwaiter().GetResult();
                    }
                    catch (Exception ex) { ReportError(ex); }
                    finally
                    {
                        JavaScript.js.SendJS = previousSender;
                        JavaScript.js.CurrentFunction = previousFunction;
                        JavaScript.js.Declared = previousDeclared;
                        Request.Exit();
                        context.Session?.RemoveRequest(context.RequestId);
                    }
                }
            });
        }

        private void Dispatch(RequestContext context)
        {
            Responsor current = this;

            if (context.Segments.Length == 0)
            {
                current.Way?.Invoke();
                Request.FlushScript();
            }

            foreach (var segment in context.Segments)
            {
                if (!current.TryGetChild(segment, out var child))
                {
                    context.StatusCode = (int)HttpStatusCode.NotFound;
                    Request.Response("Not Found");
                    return;
                }

                current = child;
                current.Way?.Invoke();
                Request.FlushScript();
            }

            current.Service?.Invoke();
        }

        private void HandleException(RequestContext context, Exception exception)
        {
            ReportError(exception);
            context.StatusCode = exception is UnauthorizedAccessException
                ? (int)HttpStatusCode.Forbidden
                : (int)HttpStatusCode.InternalServerError;
            context.ErrorMessage = exception is RemoteDelegateAuthorizationException
                ? exception.Message
                : _debugConsole ? exception.ToString() : "The request could not be completed.";

            try
            {
                Request.Response(context.ErrorMessage);
            }
            catch { }
        }

        internal void ReportSessionError(Exception exception) => ReportError(exception);

        private void ReportError(Exception exception)
        {
            Error?.Invoke(exception);
            if (_debugConsole)
                Console.Error.WriteLine(exception);
        }

        private static async Task WriteHttpErrorAsync(
            HttpListenerContext context, int statusCode, string message)
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(message);
                context.Response.StatusCode = statusCode;
                context.Response.ContentType = "text/plain; charset=utf-8";
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
                context.Response.Close();
            }
            catch { try { context.Response.Abort(); } catch { } }
        }

        internal void OnSessionClosed(WebSocketClientSession session)
        {
            _sessions.TryRemove(session.Id, out _);
        }

        internal void RenewTicket(string? ticket)
        {
            if (!string.IsNullOrWhiteSpace(ticket) && _issuedTickets.ContainsKey(ticket))
                _issuedTickets[ticket] = DateTimeOffset.UtcNow.Add(Options.BrowserTicketLifetime);
        }

        private void PruneExpiredTickets()
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var ticket in _issuedTickets)
            {
                if (ticket.Value <= now &&
                    _issuedTickets.TryRemove(ticket.Key, out _))
                {
                    foreach (var action in _remoteActions)
                    {
                        if (string.Equals(action.Value.BrowserTicket, ticket.Key,
                            StringComparison.Ordinal))
                            _remoteActions.TryRemove(action.Key, out _);
                    }
                }
            }
        }

        private void RegisterSystemRoutes()
        {
            AddService("Action", () =>
            {
                var actionId = Request.Data.ReadString("actionId");
                if (!string.IsNullOrWhiteSpace(actionId))
                {
                    InvokeRegisteredRemoteAction(actionId);
                    return;
                }

                // Compatibility path for callers that still send serialized delegates.
                var action = Request.Data.ReadString("action") ?? Request.Data.ToString();
                InvokeRemoteDelegate("Action", action);
            });

            AddService("ActionWithJSData", () =>
            {
                var action = Request.Data.ReadString("action");
                var data = Request.Data.ReadString("data") ?? "";
                if (action == null)
                    (action, data) = ReadLegacyDelegatePayload(Request.Data.ToString());
                InvokeRemoteDelegate("ActionWithJSData", action ?? "",
                    new object?[] { data ?? "" });
            });

            AddService("ActionWithJDData", () =>
            {
                var action = Request.Data.ReadString("action");
                var data = Request.Data.ReadString("data");
                if (action == null)
                    (action, data) = ReadLegacyDelegatePayload(Request.Data.ToString());
                InvokeRemoteDelegate("ActionWithJDData", action ?? "",
                    new object?[] { Monsajem_Incs.HttpService.WebData.GetData(data ?? "") });
            });

            AddService("ActionWithJMData", () =>
            {
                var action = Request.Data.ReadString("action");
                if (action == null)
                    throw new FormatException("The WebSocket file-upload request is malformed.");

                InvokeRemoteDelegate("ActionWithJMData", action,
                    new object?[] { Request.MultipartData });
            });

            AddService("Continue", () =>
            {
                Request.Continue(Request.Data.ToString());
            });

            AddService("ContinueWithData", () =>
            {
                Request.Continue(Request.QueryString["id"] ?? Request.Data.ToString());
            });
        }

        private static (string? Action, string? Data) ReadLegacyDelegatePayload(string payload)
        {
            var comma = payload.IndexOf(',');
            if (comma <= 0 ||
                !int.TryParse(payload.Substring(0, comma), out var length) ||
                length < 0 || payload.Length - comma - 1 < length)
                return (null, null);

            var actionStart = comma + 1;
            return (payload.Substring(actionStart, length),
                payload.Substring(actionStart + length));
        }

        private sealed class RemoteDelegateAuthorizationException : UnauthorizedAccessException
        {
            public RemoteDelegateAuthorizationException(string message) : base(message)
            {
            }
        }

        private void InvokeRemoteDelegate(
            string actionName, string encodedDelegate, object?[]? arguments = null)
        {
            if (!Options.EnableRemoteDelegates)
                throw new RemoteDelegateAuthorizationException(
                    "Remote delegate execution is disabled. Set EnableRemoteDelegates = true and configure AuthorizeRemoteDelegate to use js.RunAtServer.");

            if (Options.AuthorizeRemoteDelegate == null)
                throw new RemoteDelegateAuthorizationException(
                    "Remote delegate execution requires an explicit AuthorizeRemoteDelegate callback.");



            var context = new RemoteActionContext
            {
                ActionName = actionName,
                Path = Request.Path,
                RemoteAddress = Request.RemoteAddress,
                SessionId = Request.SessionId,
                IdentityName = Request.IdentityName
            };

            if (!Options.AuthorizeRemoteDelegate(context))
                throw new RemoteDelegateAuthorizationException(
                    "The remote delegate request was denied by AuthorizeRemoteDelegate.");

            var bytes = Convert.FromBase64String(encodedDelegate);
            var remoteAction = bytes.Deserialize<Delegate>();
            remoteAction.Method.Invoke(remoteAction.Target, arguments ?? Array.Empty<object>());
        }

        internal static string[] SplitPath(string path)
        {
            var question = path.IndexOf('?');
            if (question >= 0)
                path = path.Substring(0, question);

            return path.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Select(Uri.UnescapeDataString).ToArray();
        }

        internal static System.Collections.Specialized.NameValueCollection ParseQuery(string path)
        {
            var result = new System.Collections.Specialized.NameValueCollection();
            var question = path.IndexOf('?');
            if (question < 0 || question == path.Length - 1)
                return result;

            foreach (var pair in path.Substring(question + 1).Split('&',
                StringSplitOptions.RemoveEmptyEntries))
            {
                var equals = pair.IndexOf('=');
                var key = equals < 0 ? pair : pair.Substring(0, equals);
                var value = equals < 0 ? "" : pair.Substring(equals + 1);
                result.Add(WebUtility.UrlDecode(key), WebUtility.UrlDecode(value));
            }

            return result;
        }
    }

    public sealed class ResponsorData : IComparable<ResponsorData>
    {
        public Responsor? Responsor;
        public string RequestName = "";

        public int CompareTo(ResponsorData? other)
        {
            return string.Compare(RequestName, other?.RequestName,
                StringComparison.Ordinal);
        }
    }

    public class Responsor
    {
        private readonly object _sync = new();
        private readonly Dictionary<string, Responsor> _children =
            new(StringComparer.Ordinal);
        private ResponsorData[] _childArray = Array.Empty<ResponsorData>();

        public Action? Way { get; set; }
        public Action? Service { get; set; }
        public ResponsorData[] Childs
        {
            get
            {
                lock (_sync)
                    return _childArray.ToArray();
            }
        }

        public event Action<System.Net.EndPoint>? ClientMisstake;

        public Responsor(Action? Way, Action? Service)
        {
            this.Way = Way;
            this.Service = Service;
        }

        public Responsor AddService(string ServiceName, Action Way, Action Service)
        {
            return AddServiceCore(ServiceName, Way, Service);
        }

        public Responsor AddService(string ServiceName, Action Service)
        {
            return AddServiceCore(ServiceName, null, Service);
        }

        private Responsor AddServiceCore(
            string serviceName, Action? way, Action? service)
        {
            if (string.IsNullOrWhiteSpace(serviceName) ||
                serviceName.Contains('/') || serviceName.Contains('?'))
                throw new ArgumentException("A route must be one non-empty path segment.",
                    nameof(serviceName));

            lock (_sync)
            {
                if (_children.ContainsKey(serviceName))
                    throw new InvalidOperationException("The route already exists: " + serviceName);

                var child = new Responsor(way, service);
                _children.Add(serviceName, child);
                _childArray = _children
                    .Select(pair => new ResponsorData
                    {
                        RequestName = pair.Key,
                        Responsor = pair.Value
                    })
                    .OrderBy(item => item.RequestName, StringComparer.Ordinal)
                    .ToArray();

                return child;
            }
        }

        internal bool TryGetChild(string name, out Responsor child)
        {
            lock (_sync)
                return _children.TryGetValue(name, out child!);
        }

        public Responsor<TData> AddService<TData>(
            string ServiceName, Func<TData> Way, Action<TData> Service)
        {
            var child = AddService(ServiceName,
                () => Responsor<TData>.Data = Way(),
                () => Service(Responsor<TData>.Data));
            return new Responsor<TData>(child);
        }
    }

    public sealed class Responsor<TData>
    {
        private static readonly AsyncLocal<TData?> CurrentData = new();

        public static TData Data
        {
            get => CurrentData.Value!;
            internal set => CurrentData.Value = value;
        }

        public Responsor MyResponsor { get; }

        public Responsor(Responsor MyResponsor)
        {
            this.MyResponsor = MyResponsor;
        }

        public Responsor AddService(
            string ServiceName, Action<TData> Way, Action<TData> Service)
        {
            return MyResponsor.AddService(
                ServiceName,
                () => Way(Data),
                () => Service(Data));
        }

        public Responsor AddService(string ServiceName, Action<TData> Service)
        {
            return MyResponsor.AddService(ServiceName, () => Service(Data));
        }

        public Responsor<NewDataType> AddService<NewDataType>(
            string ServiceName, Func<TData, NewDataType> Way, Action<NewDataType> Service)
        {
            return MyResponsor.AddService(
                ServiceName, () => Way(Data), Service);
        }
    }
}