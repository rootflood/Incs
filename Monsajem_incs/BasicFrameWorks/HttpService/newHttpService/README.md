# newHttpService

newHttpService is a new transport implementation beside the original HttpService.
It keeps the route hierarchy and server-side request helpers, but uses one persistent
WebSocket connection per browser page for application traffic.

The first page/document request is still ordinary HTTP. After the page loads, the
automatically injected browser client opens the WebSocket endpoint. Calls, responses,
server-generated JavaScript, continuations and file uploads then use that connection.
The original HttpService folder is not modified.

## Main improvements

- A page keeps one WebSocket connection instead of creating a new HTTP connection for
  every browser-to-server operation.
- Requests are multiplexed by unique IDs, so several browser calls can be active at once.
- Responses and generated JavaScript are returned over the same connection.
- Fetch, BeginFetch and EndFetch wait for continuation messages on the WebSocket;
  they no longer post to /Continue or /ContinueWithData.
- File uploads use binary WebSocket messages instead of multipart HTTP requests and
  base64-encoded file contents.
- The server uses .NET 8 HttpListener WebSocket support, asynchronous accept/receive
  loops, serialized WebSocket sends, message-size limits and request timeouts.
- Browser reconnect uses exponential backoff. Messages not yet sent are queued; requests
  already sent when a connection is lost fail rather than being replayed automatically.
  This avoids silently executing non-idempotent operations twice.

## Basic service

Use an alias to avoid ambiguity with the original service and request types:

    using NewHttp = Monsajem_Incs.HttpService.NewHttpService;

    var service = new NewHttp.Service(
        "http://localhost:8080/",
        () => NewHttp.Request.Response("Hello from newHttpService"));

    service.AddService("health", () =>
    {
        NewHttp.Request.Response("ok");
    });

    service.Start();

The route /health is handled by the health route. AddService returns the child
route, so routes can be nested:

    var api = service.AddService("api", () => { });

    api.AddService("version", () =>
    {
        NewHttp.Request.Response("1.0");
    });

The Way callback runs before the selected route's Service callback. For a nested
route, each entered route's Way callback runs once.

## HTML and browser connection

For HTML responses, the service injects a small browser client. It connects to
ServiceOptions.WebSocketPath and exposes window.__newHttpService.

The default WebSocket path is /_newHttpService/ws. Set
ServiceOptions.InjectBrowserClient = false when the service is not serving browser
HTML or when the application supplies its own compatible client. Request.Fetch
requires the injected browser client.

The JavaScript API has been copied into this folder under
`Monsajem_Incs.HttpService.NewHttpService.JavaScript`. It owns its own script
generator and request-aware value wrappers; it does not depend on the old
`Monsajem_Incs.HttpService.JavaScript.js` static state.

Use an alias so the familiar `js` syntax remains available without importing the
old namespace:

    using NewHttp = Monsajem_Incs.HttpService.NewHttpService;
    using js = Monsajem_Incs.HttpService.NewHttpService.JavaScript.js;

The previous DOM/Ajax composition is supported:

    NewHttp.Request.Response("<!doctype html><html><head></head><body></body></html>");
    js.Document.Append(js.Ajax.Get("/Files/HTMLPage.html"));

`js.Ajax.Get`, `Get(path, data)`, `Post(path, data)` and the generic `Post<T>`
methods keep their `String_js` return value and the old callback/continuation
semantics. The compatibility `XMLHttpRequest_js` object is now only an internal
state holder: it does not instantiate browser XMLHttpRequest. It calls
`window.__newHttpService.call(...)` (or `callFormData(...)`) and raises the
same `readystatechange` continuation after the WebSocket response arrives.

The browser bootstrap is inserted at the beginning of the document head (or body
when no head exists), before page scripts can invoke `js.Ajax`. Calls made before
the socket finishes connecting remain queued in the browser client. The first HTML
document is delivered by HTTP; Ajax calls, response bodies, scripts, continuations
and file uploads use the existing persistent WebSocket.

The copied JavaScript surface also includes `js.Document`, `js.Declare`,
`js.Style`, storage access, DOM wrappers, generated functions, event handlers,
`js.RunAtServer`, `js.Fetch`, and the form/data helpers. `js.RunAtServer` now
uses the WebSocket transport through the new service's own client code.

For direct Promise-based calls, `NewHttp.Client.Call(path, data)` returns a
`String_js` expression representing a JavaScript Promise. Its resolved value has
`status`, `contentType` and `body` properties. `Client.Notify` sends a call and
logs a rejected Promise to the browser console.

The parameterless-delegate overload used by `js.RunAtServer(() => { ... })` is
registered on the server while the HTML page is being generated. The browser receives
only a random action token, and the server binds that token to the page's WebSocket
ticket. The action can be invoked only from that same page session. This path does not
serialize or deserialize a delegate sent by the browser, so it does not require setting
`EnableRemoteDelegates` or `AuthorizeRemoteDelegate`.

The typed overloads below retain the legacy serialized-delegate transport and therefore
still require the explicit remote-delegate security configuration described later:

- `NewHttp.Client.RunAtServer(Action<string>, String_js)`
- `NewHttp.Client.RunAtServer(Action<WebData[]>, Ref_js)`
- `NewHttp.Client.RunAtServer(Action<MultyPartData[]>, Ref_js)`

For `WebData[]`, the browser expression should return a FormData object containing
text fields, URLSearchParams, or an URL-encoded string. For `MultyPartData[]`, it
should return a FormData object; file contents are sent as binary WebSocket data.

## Continue a server-side operation

Fetch() pauses the current server-side handler and waits for a browser continuation.
The browser returns null unless a value or file input is supplied.

    NewHttp.Request.Fetch();

Fetch(Ref_js) evaluates a browser-side JavaScript expression and makes its JSON
result available through LastFetchData:

    var selectedValue = js.Declare.AsString;
    NewHttp.Request.Fetch(selectedValue);
    var value = NewHttp.Request.LastFetchData.ToString();

LastFetchData.FromJson<T>() reads JSON values. LastFetchData.To<T>() also accepts
the library's base64-serialized values for compatibility with the older API.

The paired form is also supported:

    NewHttp.Request.BeginFetch();
    // Work that can continue while the browser processes the emitted script.
    NewHttp.Request.EndFetch();

Fetch(HtmlElement) asks a file input element for its selected files and returns
Monsajem_Incs.HttpService.FileData[]. File content is transported as binary WebSocket
data, not base64.

## Request and response helpers

The new Request class provides:

- Request.Data, Request.LastFetchData and Request.Files
- Request.Response(string), Request.Response(byte[]) and Request.Response(Stream)
- Request.Redirect(path) and Request.CloseService()
- Request.SetContentType(type), Request.SetStatusCode(code) and Request.SetHeader(name, value)
- Request.Path, Request.Method, Request.Steps, Request.QueryString and Request.Header(name)
- Request.RemoteAddress, Request.IdentityName and Request.SessionId
- Request.GetDataFrom(path) for an outgoing HTTP GET using a shared HttpClient

Request.Response buffers the response until the route finishes. For the initial HTTP
page, output is streamed when Fetch needs the browser to connect before the handler
can continue. WebSocket responses are completed as one response message.

## Configuration

    var options = new NewHttp.ServiceOptions
    {
        WebSocketPath = "/_newHttpService/ws",
        InjectBrowserClient = true,
        MaxMessageBytes = 32 * 1024 * 1024,
        RequestTimeout = TimeSpan.FromMinutes(2),
        KeepAliveInterval = TimeSpan.FromSeconds(25),
        BrowserTicketLifetime = TimeSpan.FromMinutes(5),
        AuthenticationSchemes = System.Net.AuthenticationSchemes.Anonymous
    };

    var service = new NewHttp.Service(
        "http://localhost:8080/",
        () => NewHttp.Request.Response("ready"),
        options);

HttpListener prefix registration and operating-system URL permissions still apply.
Use an HTTPS listener prefix in deployments that require transport encryption; the
browser automatically chooses wss:// for HTTPS pages.

## Remote delegate security

Serialized delegate execution is powerful. The original implementation registered
Action, ActionWithJDData, ActionWithJMData and continuation routes automatically
and allowed delegate execution without an authorization layer.

The new implementation keeps the legacy serialized-delegate routes for compatibility,
but remote delegate execution through those routes is disabled by default. The
parameterless `js.RunAtServer(Action)` overload uses server-side action registration
and does not use this mechanism. The remaining typed overloads that serialize a
delegate require both `EnableRemoteDelegates = true` and an explicit authorization
callback:

    var options = new NewHttp.ServiceOptions
    {
        EnableRemoteDelegates = true,
        AuthorizeRemoteDelegate = request =>
            request.RemoteAddress is "127.0.0.1" or "::1"
    };

    var service = new NewHttp.Service(
        "http://localhost:8080/",
        () => NewHttp.Request.Response("ready"),
        options);

The sample is suitable only for a local-only listener. For a network service, require
authentication, use HTTPS/WSS, validate request.IdentityName as well as the remote
address in the authorization callback, and restrict network access. Do not deserialize
or invoke delegates from untrusted clients. Prefer explicit command routes for public
APIs.

When authorization blocks a remote delegate, the WebSocket response has HTTP status
403 and the browser console includes the status and the safe reason. Other server-side
exceptions retain the generic browser message unless debug logging is enabled; you can
subscribe to `service.Error` or call `service.Start(DebugConsole: true)` to inspect
the server-side exception.

## Build and compatibility

The source is part of the existing Monsajem_incs .NET 8 project and uses framework
types only; it does not add a package dependency.

The old Monsajem_Incs.HttpService namespace and its files remain unchanged. The new
server types are under Monsajem_Incs.HttpService.NewHttpService, and the isolated
JavaScript wrappers are under Monsajem_Incs.HttpService.NewHttpService.JavaScript.
Use a namespace alias for the new static js class when both implementations are
referenced by the same source file.
