using System;

namespace Monsajem_Incs.HttpService.NewHttpService.JavaScript
{
    /// <summary>
    /// Compatibility surface for the previous XMLHttpRequest wrapper.
    /// This is deliberately not a browser XMLHttpRequest: it sends the operation
    /// through the page's already-open newHttpService WebSocket.
    /// </summary>
    public sealed class XMLHttpRequest_js : Ref_js
    {
        private String_js? _path;
        private Ref_js? _data;
        private string _method = "GET";

        public void Open_Get(String_js path, bool Async)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
            _method = "GET";
            _data = null;
            EmitReadyStateChange(1);
        }

        public void Open_Post(String_js path, bool Async)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
            _method = "POST";
            _data = null;
            EmitReadyStateChange(1);
        }

        public void Send(Ref_js Data)
        {
            _data = Data;
            SendCore();
        }

        public void Send()
        {
            _data = null;
            SendCore();
        }

        private void SendCore()
        {
            if (_path is null)
                throw new InvalidOperationException("Open_Get or Open_Post must be called before Send.");

            var path = _path.HowGet;
            var xhr = HowGet;
            var method = _method;

            if (_data is MultyPartData_js)
            {
                js.SendJS(
                    "window.__newHttpService.callFormData(" +
                    path + ",null,function(){return " + _data.HowGet + ";}," +
                    "'" + method + "').then(function(__xhrResponse){" +
                    CompleteResponse(xhr, "__xhrResponse") +
                    "},function(__xhrError){" +
                    FailResponse(xhr) +
                    "});");
                return;
            }

            EmitReadyStateChange(2);
            var data = _data?.HowGet ?? "null";
            js.SendJS(
                "window.__newHttpService.call(" + path + "," + data + ",'" + method +
                "').then(function(__xhrResponse){" +
                CompleteResponse(xhr, "__xhrResponse") +
                "},function(__xhrError){" +
                FailResponse(xhr) +
                "});");
        }

        private void EmitReadyStateChange(int state)
        {
            js.SendJS(
                HowGet + ".readyState=" + state + ";" +
                "if(typeof " + HowGet + ".onreadystatechange==='function')" +
                HowGet + ".onreadystatechange();");
        }

        private static string CompleteResponse(string xhr, string response)
        {
            var body = "(typeof " + response + ".body==='string'?" +
                response + ".body:(" + response + ".body==null?'':" +
                "new TextDecoder().decode(" + response + ".body)))";

            return xhr + ".readyState=3;" +
                xhr + ".status=" + response + ".status;" +
                "if(typeof " + xhr + ".onreadystatechange==='function')" +
                xhr + ".onreadystatechange();" +
                xhr + ".responseText=" + body + ";" +
                xhr + ".readyState=4;" +
                "if(typeof " + xhr + ".onreadystatechange==='function')" +
                xhr + ".onreadystatechange();";
        }

        private static string FailResponse(string xhr)
        {
            return xhr + ".readyState=4;" +
                xhr + ".status=__xhrError.status||0;" +
                xhr + ".responseText=__xhrError.body||'';" +
                "if(typeof " + xhr + ".onreadystatechange==='function')" +
                xhr + ".onreadystatechange();" +
                "console.error('newHttpService WebSocket request failed:',__xhrError);";
        }

        public Runable_js onreadystatechange
        {
            get => GetInner<Runable_js>("onreadystatechange");
            set => onreadystatechange.Set(value);
        }

        public String_js responseText => GetInner<String_js>("responseText");

        public Number_js readyState => GetInner<Number_js>("readyState");

        public Number_js status => GetInner<Number_js>("status");

        internal override string HowDeclare =>
            "({readyState:0,status:0,responseText:'',onreadystatechange:null})";
    }
}
