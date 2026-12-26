using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Monsajem_Incs.Serialization;
using Monsajem_Incs.HttpService.NewHttpService.JavaScript;

namespace Monsajem_Incs.HttpService.NewHttpService
{
    /// <summary>
    /// Data supplied with the current HTTP or WebSocket request.
    /// </summary>
    public sealed class RequestData
    {
        private readonly string _value;

        internal RequestData(string value)
        {
            _value = value ?? "";
        }

        public override string ToString()
        {
            if (_value.Length > 1 && _value[0] == '"')
            {
                try { return JsonSerializer.Deserialize<string>(_value) ?? ""; }
                catch { }
            }

            return _value;
        }

        public T? To<T>()
        {
            var value = ToString();
            if (value.Length == 0)
                return default;

            try
            {
                return JsonSerializer.Deserialize<T>(_value);
            }
            catch (JsonException)
            {
                try
                {
                    return Convert.FromBase64String(value).Deserialize<T>();
                }
                catch (FormatException)
                {
                    return JsonSerializer.Deserialize<T>(value);
                }
            }
        }

        public T? FromJson<T>()
        {
            return JsonSerializer.Deserialize<T>(_value);
        }

        public string? ReadString(string name)
        {
            try
            {
                using var document = JsonDocument.Parse(_value);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty(name, out var property) ||
                    property.ValueKind == JsonValueKind.Null)
                    return null;

                return property.ValueKind == JsonValueKind.String
                    ? property.GetString()
                    : property.GetRawText();
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Static request helpers, scoped to the currently executing route.
    /// AsyncLocal keeps the request context isolated when requests execute concurrently.
    /// </summary>
    public static class Request
    {
        private static readonly AsyncLocal<RequestContext?> CurrentContext = new();
        private static readonly HttpClient SharedHttpClient = new();

        internal static void Enter(RequestContext context)
        {
            CurrentContext.Value = context;
        }

        internal static void Exit()
        {
            CurrentContext.Value = null;
        }

        private static RequestContext Current =>
            CurrentContext.Value ?? throw new InvalidOperationException(
                "This operation must run inside a NewHttpService request handler.");

        internal static string? BrowserTicket => Current.BrowserTicket;

        internal static string RegisterRemoteAction(Action action)
        {
            if (action == null)
                throw new ArgumentNullException(nameof(action));

            var context = Current;
            var ticket = context.BrowserTicket ??
                throw new InvalidOperationException(
                    "js.RunAtServer(Action) must be registered while generating an HTML page with InjectBrowserClient enabled.");

            return context.Service.RegisterRemoteAction(ticket, action);
        }

        public static HttpListenerContext? MyContext => CurrentContext.Value?.HttpContext;
        public static string[] Steps => CurrentContext.Value?.Segments ?? Array.Empty<string>();
        public static RequestData Data => new(Current.Payload);
        public static RequestData LastFetchData => new(Current.LastFetchValue ?? "");
        public static Monsajem_Incs.HttpService.FileData[] Files => Current.Files;

        public static Monsajem_Incs.HttpService.MultyPartData[] MultipartData
        {
            get
            {
                var context = Current;
                var result = new System.Collections.Generic.List<Monsajem_Incs.HttpService.MultyPartData>();

                foreach (var file in context.UploadedFiles)
                {
                    result.Add(new Monsajem_Incs.HttpService.MultyPartData
                    {
                        ContentDisposition = new[]
                        {
                            new Monsajem_Incs.HttpService.WebData("name", file.FieldName),
                            new Monsajem_Incs.HttpService.WebData("filename", file.FileName)
                        },
                        ContentType = file.ContentType,
                        Data = file.Data
                    });
                }

                var fields = Data.ReadString("fields");
                if (!string.IsNullOrEmpty(fields))
                {
                    try
                    {
                        using var document = JsonDocument.Parse(fields);
                        if (document.RootElement.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var property in document.RootElement.EnumerateObject())
                            {
                                if (property.Value.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var item in property.Value.EnumerateArray())
                                        result.Add(CreateTextPart(property.Name, item));
                                }
                                else
                                {
                                    result.Add(CreateTextPart(property.Name, property.Value));
                                }
                            }
                        }
                    }
                    catch (JsonException) { }
                }

                return result.ToArray();
            }
        }

        private static Monsajem_Incs.HttpService.MultyPartData CreateTextPart(
            string name, JsonElement value)
        {
            var text = value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? ""
                : value.GetRawText();

            return new Monsajem_Incs.HttpService.MultyPartData
            {
                ContentDisposition = new[]
                {
                    new Monsajem_Incs.HttpService.WebData("name", name)
                },
                ContentType = "text/plain; charset=utf-8",
                Data = Encoding.UTF8.GetBytes(text)
            };
        }
        public static string Path => Current.Path;
        public static string Method => Current.Method;
        public static string? RemoteAddress =>
            Current.RemoteAddress ?? Current.HttpContext?.Request.RemoteEndPoint?.Address.ToString();
        public static string? IdentityName =>
            Current.IdentityName ?? Current.HttpContext?.User?.Identity?.Name;
        public static string? SessionId => Current.Session?.Id;
        public static System.Collections.Specialized.NameValueCollection QueryString =>
            Current.QueryString;

        public static string? Header(string name)
        {
            return Current.HttpContext?.Request.Headers[name];
        }

        public static void SetContentType(MimeType contentType)
        {
            if (contentType == null)
                throw new ArgumentNullException(nameof(contentType));

            SetContentType(contentType.Name);
        }

        public static void SetContentType(string contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType))
                throw new ArgumentException("Content type cannot be empty.", nameof(contentType));

            Current.ContentType = contentType;
            Current.IsHtml = contentType.StartsWith("text/html",
                StringComparison.OrdinalIgnoreCase);
        }

        public static void SetStatusCode(int statusCode)
        {
            if (statusCode < 100 || statusCode > 599)
                throw new ArgumentOutOfRangeException(nameof(statusCode));

            var context = Current;
            if (context.IsStreamingHttpResponse)
                throw new InvalidOperationException("The HTTP status code cannot be changed after the response has started.");

            context.StatusCode = statusCode;
        }

        public static void SetHeader(string name, string value)
        {
            var context = Current;
            if (context.HttpContext == null)
                throw new InvalidOperationException("HTTP response headers are only available for the initial HTTP request.");

            if (context.IsStreamingHttpResponse)
                throw new InvalidOperationException("HTTP headers cannot be changed after the response has started.");

            context.HttpContext.Response.Headers[name] = value;
        }

        public static void Response(Stream stream)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));

            FlushScript();
            var context = Current;
            if (context.ContentType == "text/html; charset=utf-8")
                context.ContentType = "application/octet-stream";
            context.IsHtml = false;

            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            WriteResponseBytes(context, buffer.ToArray());
        }

        public static void Response(byte[] buffer)
        {
            if (buffer == null)
                throw new ArgumentNullException(nameof(buffer));

            FlushScript();
            var context = Current;
            if (context.ContentType == "text/html; charset=utf-8")
                context.ContentType = "application/octet-stream";
            context.IsHtml = false;
            WriteResponseBytes(context, buffer);
        }

        public static void Response(string data)
        {
            FlushScript();
            var context = Current;
            context.IsHtml = context.ContentType.StartsWith("text/html",
                StringComparison.OrdinalIgnoreCase);
            if (context.ContentType == "application/octet-stream")
                context.ContentType = "text/html; charset=utf-8";

            WriteResponseBytes(context, Encoding.UTF8.GetBytes(data ?? ""));
        }

        private static void WriteResponseBytes(RequestContext context, byte[] bytes)
        {
            context.IsCompleted = false;

            if (context.HttpContext != null)
            {
                if (context.IsStreamingHttpResponse)
                    context.HttpContext.Response.OutputStream.Write(bytes, 0, bytes.Length);
                else
                    context.HttpBuffer.Write(bytes, 0, bytes.Length);
            }
            else
            {
                context.ResponseBuffer.Write(bytes, 0, bytes.Length);
            }
        }

        public static void Redirect(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Redirect path cannot be empty.", nameof(path));

            FlushScript();
            var context = Current;
            context.RedirectLocation = path;
            context.StatusCode = (int)HttpStatusCode.Redirect;
            context.IsCompleted = true;
            throw new RequestClosedException();
        }

        /// <summary>
        /// Waits for the browser to continue this server-side operation.
        /// The continuation is sent over the current WebSocket, not a second HTTP request.
        /// </summary>
        public static void Fetch()
        {
            FetchValue("null");
        }

        /// <summary>
        /// Evaluates a browser-side JavaScript expression and returns its JSON value
        /// through LastFetchData.
        /// </summary>
        public static void Fetch(Ref_js value)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            FetchValue(value.HowGet);
        }

        private static void FetchValue(string expression)
        {
            var context = Current;
            var session = GetSession(context);
            var id = Guid.NewGuid().ToString("N");
            var completion = session.RegisterContinuation(id);

            try
            {
                var script = "window.__newHttpService.fetchValue(" +
                    JsonSerializer.Serialize(id) + ",function(){return " + expression + ";});";
                session.SendScriptAsync(script, context.CancellationToken)
                    .GetAwaiter().GetResult();

                var result = completion.Task.WaitAsync(
                    context.Service.Options.RequestTimeout, context.CancellationToken)
                    .GetAwaiter().GetResult();

                if (result.Error != null)
                    throw new InvalidOperationException(result.Error);

                context.LastFetchValue = result.JsonValue;
                context.Payload = result.JsonValue ?? "null";
            }
            finally
            {
                session.RemoveContinuation(id);
            }
        }

        /// <summary>
        /// Requests files from a browser file input. The files are sent as a binary
        /// WebSocket message; their contents are not base64 encoded.
        /// </summary>
        public static Monsajem_Incs.HttpService.FileData[] Fetch(HtmlElement input)
        {
            if (input == null)
                throw new ArgumentNullException(nameof(input));

            var context = Current;
            var session = GetSession(context);
            var id = Guid.NewGuid().ToString("N");
            var completion = session.RegisterContinuation(id);

            try
            {
                var script = "window.__newHttpService.uploadFiles(" +
                    JsonSerializer.Serialize(id) + ",function(){return " + input.HowGet + ";});";
                session.SendScriptAsync(script, context.CancellationToken)
                    .GetAwaiter().GetResult();

                var result = completion.Task.WaitAsync(
                    context.Service.Options.RequestTimeout, context.CancellationToken)
                    .GetAwaiter().GetResult();

                if (result.Error != null)
                    throw new InvalidOperationException(result.Error);

                context.LastFetchValue = null;
                return result.UploadedFiles.Select(file =>
                    new Monsajem_Incs.HttpService.FileData
                    {
                        Name = file.FileName,
                        Data = file.Data
                    }).ToArray();
            }
            finally
            {
                session.RemoveContinuation(id);
            }
        }

        public static void BeginFetch()
        {
            var context = Current;
            if (context.PendingFetchId != null)
                throw new InvalidOperationException("EndFetch must be called before starting another fetch.");

            var session = GetSession(context);
            var id = Guid.NewGuid().ToString("N");
            var completion = session.RegisterContinuation(id);
            context.PendingFetchId = id;
            context.PendingFetchTask = completion.Task;

            session.SendScriptAsync(
                "window.__newHttpService.sendContinue(" + JsonSerializer.Serialize(id) + ",null);",
                context.CancellationToken).GetAwaiter().GetResult();
        }

        public static void EndFetch()
        {
            var context = Current;
            var id = context.PendingFetchId ??
                throw new InvalidOperationException("BeginFetch must be called before EndFetch.");

            var session = context.Session ??
                context.SessionReady.Task.WaitAsync(context.Service.Options.RequestTimeout,
                    context.CancellationToken).GetAwaiter().GetResult();
            var pendingTask = context.PendingFetchTask ??
                throw new InvalidOperationException("The pending continuation was not registered.");

            try
            {
                var result = pendingTask.WaitAsync(
                    context.Service.Options.RequestTimeout, context.CancellationToken)
                    .GetAwaiter().GetResult();

                if (result.Error != null)
                    throw new InvalidOperationException(result.Error);

                context.LastFetchValue = result.JsonValue;
                context.Payload = result.JsonValue ?? "null";
            }
            finally
            {
                session.RemoveContinuation(id);
                context.PendingFetchId = null;
                context.PendingFetchTask = null;
            }
        }

        internal static void Continue(string id)
        {
            var context = Current;
            context.Session?.ContinueExternally(id, context.Payload);
        }

        public static void CloseService()
        {
            FlushScript();
            var context = Current;
            context.IsHtml = false;
            context.IsCompleted = true;
            throw new RequestClosedException();
        }

        public static void FlushScript()
        {
            var context = CurrentContext.Value;
            if (context == null)
                return;

            if (context.MainFunction != null)
            {
                var main = context.MainFunction;
                main.EndFunction();
                main.Run_Exact();
                context.MainFunction = null;
                JavaScript.js.CurrentFunction = null;
            }

            if (context.ScriptBuffer.Length == 0)
                return;

            var script = context.ScriptBuffer.ToString();
            context.ScriptBuffer.Clear();

            if (context.HttpContext != null)
            {
                var htmlScript = Encoding.UTF8.GetBytes("<script>\n" + script + "\n</script>");
                if (context.IsStreamingHttpResponse)
                    context.HttpContext.Response.OutputStream.Write(htmlScript, 0, htmlScript.Length);
                else
                    context.HttpBuffer.Write(htmlScript, 0, htmlScript.Length);
            }
            else if (context.Session != null)
            {
                context.Session.SendScriptAsync(script, context.CancellationToken)
                    .GetAwaiter().GetResult();
            }
        }

        internal static void SendScript(string script)
        {
            var context = CurrentContext.Value;
            if (context == null || string.IsNullOrEmpty(script))
                return;

            if (context.MainFunction == null && !context.InitializingMainFunction)
            {
                context.InitializingMainFunction = true;
                try
                {
                    var main = JavaScript.js.Declare[() => { }];
                    context.MainFunction = main;
                    JavaScript.js.CurrentFunction = main;
                    main.WaitForHandle();
                }
                finally
                {
                    context.InitializingMainFunction = false;
                }
            }

            context.ScriptBuffer.Append(script);
        }

        internal static void FinalizeHttpResponse(RequestContext context)
        {
            var httpContext = context.HttpContext;
            if (httpContext == null)
                return;

            try
            {
                if (context.RedirectLocation != null)
                {
                    if (context.IsStreamingHttpResponse)
                        throw new InvalidOperationException("A redirect cannot be sent after an HTTP response has started.");

                    httpContext.Response.StatusCode = context.StatusCode;
                    httpContext.Response.RedirectLocation = context.RedirectLocation;
                    httpContext.Response.Close();
                    context.IsCompleted = true;
                    return;
                }

                if (!context.IsStreamingHttpResponse)
                {
                    httpContext.Response.StatusCode = context.StatusCode;
                    httpContext.Response.ContentType = context.ContentType;
                    var suppressBody = context.StatusCode == (int)HttpStatusCode.NoContent ||
                        context.StatusCode == 205 ||
                        context.StatusCode == (int)HttpStatusCode.NotModified ||
                        context.StatusCode < 200;

                    var bytes = suppressBody
                        ? Array.Empty<byte>()
                        : context.HttpBuffer.ToArray();

                    if (!suppressBody && context.IsHtml &&
                        context.Service.Options.InjectBrowserClient &&
                        httpContext.Request.HttpMethod != "HEAD")
                    {
                        bytes = BrowserClient.Inject(
                            bytes, context.Service.Options.WebSocketPath,
                            context.BrowserTicket ?? "");
                    }

                    httpContext.Response.ContentLength64 = bytes.Length;
                    if (httpContext.Request.HttpMethod != "HEAD" && bytes.Length > 0)
                        httpContext.Response.OutputStream.Write(bytes, 0, bytes.Length);
                }

                httpContext.Response.Close();
                context.IsCompleted = true;
            }
            catch
            {
                try { httpContext.Response.Abort(); } catch { }
                throw;
            }
        }

        private static WebSocketClientSession GetSession(RequestContext context)
        {
            FlushScript();

            if (context.Session != null)
                return context.Session;

            if (context.HttpContext == null || !context.Service.Options.InjectBrowserClient ||
                string.IsNullOrEmpty(context.BrowserTicket))
                throw new InvalidOperationException(
                    "A WebSocket client is not attached to this request. The browser client is available only for ticketed HTML page requests.");

            EnsureBrowserClientAndFlush(context);

            var session = context.SessionReady.Task.WaitAsync(
                context.Service.Options.RequestTimeout, context.CancellationToken)
                .GetAwaiter().GetResult();

            context.Session = session;
            return session;
        }

        private static void EnsureBrowserClientAndFlush(RequestContext context)
        {
            if (context.HttpContext == null || context.IsStreamingHttpResponse)
                return;

            if (!context.IsHtml || !context.Service.Options.InjectBrowserClient)
                throw new InvalidOperationException(
                    "The browser WebSocket client can only be injected into HTML responses.");

            var httpResponse = context.HttpContext.Response;
            httpResponse.StatusCode = context.StatusCode;
            httpResponse.ContentType = context.ContentType;
            httpResponse.SendChunked = true;

            var bytes = BrowserClient.Inject(
                context.HttpBuffer.ToArray(), context.Service.Options.WebSocketPath,
                context.BrowserTicket ?? "");

            if (context.HttpContext.Request.HttpMethod != "HEAD" && bytes.Length > 0)
                httpResponse.OutputStream.Write(bytes, 0, bytes.Length);

            context.HttpBuffer.SetLength(0);
            context.IsStreamingHttpResponse = true;
            httpResponse.OutputStream.Flush();
        }

        public static string GetDataFrom(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Path cannot be empty.", nameof(path));

            var context = CurrentContext.Value;
            if (Uri.TryCreate(path, UriKind.Relative, out _))
            {
                var baseUri = context?.BaseUri ?? context?.HttpContext?.Request.Url;
                if (baseUri != null)
                    path = new Uri(baseUri, path).AbsoluteUri;
            }

            if (!Uri.TryCreate(path, UriKind.Absolute, out _))
                throw new UriFormatException("An absolute URL is required outside an HTTP request.");

            return SharedHttpClient.GetStringAsync(path).GetAwaiter().GetResult();
        }
    }

    public sealed class MimeType
    {
        public MimeType(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("MIME type cannot be empty.", nameof(name));
            Name = name;
        }

        public readonly string Name;

        public static readonly MimeType Text_Plain = new("text/plain");
        public static readonly MimeType Text_Html = new("text/html; charset=utf-8");
        public static readonly MimeType Text_Css = new("text/css");
        public static readonly MimeType Text_Javascript = new("text/javascript");
        public static readonly MimeType Application_Json = new("application/json");
        public static readonly MimeType Application_OctetStream = new("application/octet-stream");
    }

    internal sealed class RequestClosedException : Exception
    {
    }
}
