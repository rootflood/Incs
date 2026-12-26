using System;
using System.Text;
using System.Text.Json;
using Monsajem_Incs.HttpService.NewHttpService.JavaScript;
using Monsajem_Incs.Serialization;

namespace Monsajem_Incs.HttpService.NewHttpService
{
    internal static class BrowserClient
    {
        public static byte[] Inject(byte[] htmlBytes, string webSocketPath, string ticket)
        {
            var html = Encoding.UTF8.GetString(htmlBytes);
            var script = "<script>\n" + CreateScript(webSocketPath, ticket) + "\n</script>";
            var lower = html.ToLowerInvariant();
            var headStart = lower.IndexOf("<head", StringComparison.Ordinal);
            var insertion = -1;

            // Install the WebSocket client before page scripts can call js.Ajax.
            // Calls made before the socket opens are queued by the browser client.
            if (headStart >= 0)
            {
                var headEnd = lower.IndexOf('>', headStart);
                if (headEnd >= 0)
                    insertion = headEnd + 1;
            }

            if (insertion < 0)
            {
                var bodyStart = lower.IndexOf("<body", StringComparison.Ordinal);
                if (bodyStart >= 0)
                {
                    var bodyEnd = lower.IndexOf('>', bodyStart);
                    if (bodyEnd >= 0)
                        insertion = bodyEnd + 1;
                }
            }

            if (insertion >= 0)
                html = html.Insert(insertion, script);
            else
                html = script + html;

            return Encoding.UTF8.GetBytes(html);
        }

        private static string CreateScript(string webSocketPath, string ticket)
        {
            var endpoint = JsonSerializer.Serialize(webSocketPath);
            var sessionTicket = JsonSerializer.Serialize(ticket);

            var script = """
(function () {
    var endpoint = __NEW_HTTP_SERVICE_ENDPOINT__;
    var ticket = __NEW_HTTP_SERVICE_TICKET__;
    if (window.__newHttpService && window.__newHttpService._ticket === ticket)
        return;

    var socket = null;
    var reconnectDelay = 250;
    var reconnectTimer = null;
    var queue = [];
    var pending = new Map();
    var closedByUser = false;
    var sessionId = null;

    function sendEntry(entry) {
        if (!socket || socket.readyState !== WebSocket.OPEN) {
            queue.push(entry);
            return;
        }

        socket.send(entry.data);
        if (entry.pendingId) {
            var item = pending.get(entry.pendingId);
            if (item) item.sent = true;
        }
    }

    function flushQueue() {
        while (queue.length && socket && socket.readyState === WebSocket.OPEN) {
            var entry = queue.shift();
            try {
                socket.send(entry.data);
                if (entry.pendingId) {
                    var item = pending.get(entry.pendingId);
                    if (item) item.sent = true;
                }
            } catch (error) {
                queue.unshift(entry);
                break;
            }
        }
    }

    function sendJson(message, pendingId) {
        sendEntry({
            data: JSON.stringify(message),
            pendingId: pendingId || null
        });
    }

    function rejectSentRequests(reason) {
        pending.forEach(function (item, id) {
            if (item.sent) {
                item.reject(new Error(reason || "WebSocket connection was interrupted."));
                pending.delete(id);
            }
        });
    }

    function connect() {
        if (closedByUser)
            return;

        var address = new URL(endpoint, window.location.href);
        address.protocol = window.location.protocol === "https:" ? "wss:" : "ws:";
        address.searchParams.set("ticket", ticket);

        try {
            socket = new WebSocket(address.toString());
        } catch (error) {
            scheduleReconnect();
            return;
        }

        socket.onopen = function () {
            reconnectDelay = 250;
            flushQueue();
        };

        socket.onmessage = function (event) {
            var message;
            try {
                message = JSON.parse(event.data);
            } catch (error) {
                return;
            }

            if (message.type === "ready") {
                sessionId = message.sessionId || null;
                return;
            }

            if (message.type === "pong")
                return;

            if (message.type === "script") {
                var script = document.createElement("script");
                script.textContent = message.code || "";
                (document.head || document.documentElement).appendChild(script);
                script.remove();
                return;
            }

            if (message.type === "redirect") {
                var redirectRequest = pending.get(message.id);
                if (redirectRequest) {
                    pending.delete(message.id);
                    redirectRequest.resolve({
                        status: message.status || 302,
                        contentType: "text/plain",
                        body: ""
                    });
                }
                if (message.location)
                    window.location.assign(message.location);
                return;
            }

            if (message.type === "response") {
                var item = pending.get(message.id);
                if (!item)
                    return;

                pending.delete(message.id);

                var body = message.body;
                if (message.encoding === "base64") {
                    var binary = window.atob(body || "");
                    var bytes = new Uint8Array(binary.length);
                    for (var i = 0; i < binary.length; i++)
                        bytes[i] = binary.charCodeAt(i);
                    body = bytes;
                }

                if (message.status >= 400) {
                    var responseBody = body;
                    if (responseBody instanceof Uint8Array)
                        responseBody = new TextDecoder().decode(responseBody);

                    var responseError = new Error(
                        "newHttpService request failed (HTTP " + message.status + "): " +
                        (message.error || responseBody || "Request failed."));
                    responseError.status = message.status;
                    responseError.contentType = message.contentType;
                    responseError.body = responseBody || "";
                    item.reject(responseError);
                    return;
                }

                item.resolve({
                    status: message.status,
                    contentType: message.contentType,
                    body: body
                });
            }
        };

        socket.onerror = function () {
            try { socket.close(); } catch (error) { }
        };

        socket.onclose = function () {
            rejectSentRequests("WebSocket connection was lost; in-flight requests were not replayed.");
            scheduleReconnect();
        };
    }

    function scheduleReconnect() {
        if (closedByUser || reconnectTimer !== null)
            return;

        reconnectTimer = window.setTimeout(function () {
            reconnectTimer = null;
            connect();
        }, reconnectDelay);

        reconnectDelay = Math.min(reconnectDelay * 2, 10000);
    }

    function makeId() {
        if (window.crypto && window.crypto.randomUUID)
            return window.crypto.randomUUID().replace(/-/g, "");
        return Date.now().toString(36) + Math.random().toString(36).slice(2);
    }

    function call(path, data, method) {
        var id = makeId();
        return new Promise(function (resolve, reject) {
            pending.set(id, { resolve: resolve, reject: reject, sent: false });
            sendJson({
                type: "request",
                id: id,
                path: path,
                method: method || "WS",
                data: data === undefined ? null : data
            }, id);
        });
    }

    function sendContinue(id, value) {
        sendJson({
            type: "continue",
            id: id,
            value: value === undefined ? null : value
        });
    }

    function fetchValue(id, getter) {
        try {
            sendContinue(id, getter ? getter() : null);
        } catch (error) {
            sendJson({ type: "continue", id: id, error: String(error) });
        }
    }

    function sendBinary(header, files, pendingId) {
        var headerBytes = new TextEncoder().encode(JSON.stringify(header));
        var prefix = new Uint8Array(4);
        new DataView(prefix.buffer).setUint32(0, headerBytes.length, false);

        var parts = [prefix, headerBytes];
        for (var i = 0; i < files.length; i++)
            parts.push(files[i]);

        sendEntry({ data: new Blob(parts), pendingId: pendingId || null });
    }

    function uploadFiles(id, getter) {
        try {
            var element = getter ? getter() : null;
            var files = element && element.files ? Array.from(element.files) : [];
            var metadata = files.map(function (file) {
                return {
                    name: element && element.name ? element.name : file.name,
                    fieldName: element && element.name ? element.name : "",
                    fileName: file.name,
                    contentType: file.type || "application/octet-stream",
                    length: file.size
                };
            });

            sendBinary({ type: "continue", id: id, files: metadata }, files);
        } catch (error) {
            sendJson({ type: "continue", id: id, error: String(error) });
        }
    }

    function formDataValues(formData) {
        var values = {};
        var files = [];

        formData.forEach(function (value, key) {
            if (value instanceof File) {
                files.push({ key: key, file: value });
            } else {
                if (Object.prototype.hasOwnProperty.call(values, key)) {
                    if (!Array.isArray(values[key]))
                        values[key] = [values[key]];
                    values[key].push(String(value));
                } else {
                    values[key] = String(value);
                }
            }
        });

        return { values: values, files: files };
    }

    function callFormData(path, action, getter, method) {
        try {
            var form = getter ? getter() : null;
            if (!(form instanceof FormData))
                throw new Error("The expression must return a FormData object.");

            var collected = formDataValues(form);
            var files = collected.files.map(function (item) { return item.file; });
            var metadata = collected.files.map(function (item) {
                return {
                    name: item.key,
                    fieldName: item.key,
                    fileName: item.file.name || item.key,
                    contentType: item.file.type || "application/octet-stream",
                    length: item.file.size
                };
            });

            var id = makeId();
            return new Promise(function (resolve, reject) {
                pending.set(id, { resolve: resolve, reject: reject, sent: false });
                sendBinary({
                    type: "request",
                    id: id,
                    path: path,
                    method: method || "WS",
                    data: { action: action, fields: collected.values },
                    files: metadata
                }, files, id);
            });
        } catch (error) {
            return Promise.reject(error);
        }
    }

    function callData(path, action, getter) {
        try {
            var value = getter ? getter() : null;
            var data = "";

            if (value instanceof FormData) {
                var pairs = [];
                value.forEach(function (entry, key) {
                    if (!(entry instanceof File))
                        pairs.push(encodeURIComponent(key) + "=" + encodeURIComponent(String(entry)));
                });
                data = pairs.join("&");
            } else if (value instanceof URLSearchParams) {
                data = value.toString();
            } else if (typeof value === "string") {
                data = value;
            } else if (value != null) {
                data = JSON.stringify(value);
            }

            return call(path, { action: action, data: data });
        } catch (error) {
            return Promise.reject(error);
        }
    }

    window.__newHttpService = {
        _ticket: ticket,
        get sessionId() { return sessionId; },
        call: call,
        callData: callData,
        callFormData: callFormData,
        sendContinue: sendContinue,
        fetchValue: fetchValue,
        uploadFiles: uploadFiles,
        close: function () {
            closedByUser = true;
            if (reconnectTimer !== null)
                window.clearTimeout(reconnectTimer);
            if (socket)
                socket.close();
        }
    };

    window.setInterval(function () {
        if (socket && socket.readyState === WebSocket.OPEN)
            sendJson({ type: "ping" });
    }, 25000);

    window.addEventListener("beforeunload", function () {
        if (socket)
            socket.close();
    });

    connect();
})();
""";

            return script
                .Replace("__NEW_HTTP_SERVICE_ENDPOINT__", endpoint, StringComparison.Ordinal)
                .Replace("__NEW_HTTP_SERVICE_TICKET__", sessionTicket, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Browser-side helpers that replace the old Ajax-based RunAtServer calls.
    /// These helpers emit calls through the current persistent WebSocket.
    /// </summary>
    public static class Client
    {
        public static String_js Call(string path, Ref_js? data = null)
        {
            return new String_js
            {
                HowGet = "window.__newHttpService.call(" +
                    JsonSerializer.Serialize(path) + "," + (data?.HowGet ?? "null") + ")"
            };
        }

        public static String_js Call(String_js path, Ref_js? data = null)
        {
            return new String_js
            {
                HowGet = "window.__newHttpService.call(" +
                    path.HowGet + "," + (data?.HowGet ?? "null") + ")"
            };
        }

        public static void RunAtServer(Action action)
        {
            var actionId = Request.RegisterRemoteAction(action);
            EmitCall("/Action",
                "{actionId:" + JsonSerializer.Serialize(actionId) + "}");
        }

        public static void RunAtServer(Action<string> action, String_js data)
        {
            var encoded = EncodeDelegate(action);
            EmitCall("/ActionWithJSData",
                "{action:" + JsonSerializer.Serialize(encoded) +
                ",data:" + data.HowGet + "}");
        }

        public static void RunAtServer(Action<Monsajem_Incs.HttpService.WebData[]> action,
            Ref_js formData)
        {
            var encoded = EncodeDelegate(action);
            EmitRaw("window.__newHttpService.callData('/ActionWithJDData'," +
                JsonSerializer.Serialize(encoded) +
                ",function(){return " + formData.HowGet + ";}).catch(function(error){console.error(error);});");
        }

        public static void RunAtServer(
            Action<Monsajem_Incs.HttpService.MultyPartData[]> action, Ref_js formData)
        {
            var encoded = EncodeDelegate(action);
            EmitRaw("window.__newHttpService.callFormData('/ActionWithJMData'," +
                JsonSerializer.Serialize(encoded) +
                ",function(){return " + formData.HowGet + ";}).catch(function(error){console.error(error);});");
        }

        public static void Notify(string path, Ref_js? data = null)
        {
            var call = Call(path, data);
            EmitRaw(call.HowGet + ".catch(function(error){console.error(error);});");
        }

        private static string EncodeDelegate(Delegate action)
        {
            if (action == null)
                throw new ArgumentNullException(nameof(action));

            return Convert.ToBase64String(action.Serialize<Delegate>());
        }

        private static void EmitCall(string path, string data)
        {
            EmitRaw("window.__newHttpService.call(" +
                JsonSerializer.Serialize(path) + "," + data +
                ").catch(function(error){console.error(error);});");
        }

        private static void EmitRaw(string script)
        {
            var sender = JavaScript.js.SendJS ??
                throw new InvalidOperationException("Client helpers must be used inside a NewHttpService request handler.");
            sender(script);
        }
    }
}