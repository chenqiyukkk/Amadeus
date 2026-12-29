using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Amadeus
{
    // No sockets, registry access, real displays or WebView instances.
    internal static class ContractChecks
    {
        static void Require(bool ok, string failure)
        {
            if (!ok) throw new InvalidOperationException(failure);
        }

        internal static async Task Run(Action<string> pass)
        {
            try
            {
                await CheckRequests();
                pass("UTF-8 chat POST, fixed endpoint and stable session");
                await CheckErrors();
                pass("Mock redirects and HTTP errors rejected without retries");
                CheckStates();
                pass("Reply validation, state and action defaults, frame rates");
                CheckSimulation();
                pass("Offline gestures and fallback");
                CheckLogin();
                pass("Startup command quoting, arguments and ownership");
                CheckScreens();
                pass("Fullscreen detection across simulated monitor bounds");
                CheckOrigin();
                pass("Local page origin boundaries");
            }
            catch (InvalidOperationException) { throw; }
            catch (Exception error)
            {
                throw new InvalidOperationException("Unexpected contract check failure: " + error.GetType().Name, error);
            }
        }

        sealed class MockChat : HttpMessageHandler
        {
            internal int Calls;
            internal string ExpectedText, Session;
            internal HttpStatusCode Status = HttpStatusCode.OK;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Calls++;
                Require(request.Method == HttpMethod.Post &&
                    request.RequestUri.AbsoluteUri == "http://127.0.0.1:18765/v1/chat", "Unexpected method or destination");
                var type = request.Content.Headers.ContentType;
                Require(type != null && type.MediaType == "application/json" &&
                    String.Equals(type.CharSet, "utf-8", StringComparison.OrdinalIgnoreCase), "Expected UTF-8 JSON");
                var bytes = await request.Content.ReadAsByteArrayAsync();
                var json = new UTF8Encoding(false, true).GetString(bytes);
                var fields = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
                object text, id;
                Require(fields.Count == 2 && fields.TryGetValue("text", out text) &&
                    (text as string) == ExpectedText, "Missing, altered or extra request data");
                Require(fields.TryGetValue("session_id", out id) && !String.IsNullOrWhiteSpace(id as string),
                    "Expected a non-empty session_id");
                if (Session == null) Session = (string)id;
                Require(Session == (string)id, "Session changed between messages");
                // A valid payload even on failure ensures status is checked before decoding.
                var response = new HttpResponseMessage(Status) {
                    Content = new StringContent("{\"state\":\"speaking\",\"action\":\"nod\",\"text\":\"收到。\"}",
                        Encoding.UTF8, "application/json")
                };
                if ((int)Status / 100 == 3)
                    response.Headers.Location = new Uri("https://redirect.invalid/ignored");
                return response;
            }
        }

        static async Task CheckRequests()
        {
            var mock = new MockChat();
            using (var chat = new Conversation(mock))
            {
                foreach (var input in new[] { "你好，\"A\"。\n\\测试 🌍", "继续对话" })
                {
                    mock.ExpectedText = input;
                    var reply = await chat.SendAsync(input, CancellationToken.None);
                    Require(reply.state == "speaking" && reply.action == "nod" && reply.text == "收到。",
                        "Decoded reply did not match the service response");
                }
                Require(mock.Calls == 2, "Expected one request per message");
            }
        }

        static async Task CheckErrors()
        {
            var mock = new MockChat { ExpectedText = "test" };
            using (var chat = new Conversation(mock))
            {
                foreach (var code in new[] { HttpStatusCode.Found, HttpStatusCode.TemporaryRedirect,
                    HttpStatusCode.BadRequest, HttpStatusCode.InternalServerError })
                {
                    mock.Status = code;
                    int before = mock.Calls;
                    bool rejected = false;
                    try { await chat.SendAsync(mock.ExpectedText, CancellationToken.None); }
                    catch (HttpRequestException) { rejected = true; }
                    Require(rejected && mock.Calls == before + 1, "Expected one rejected HTTP response for " + code);
                }
            }
        }

        static void CheckStates()
        {
            foreach (var phase in new[] { "idle", "listening", "thinking", "speaking" })
            foreach (var gesture in new[] { "none", "nod", "wave", "raise_hand", "ponder", "explain",
                "shrug", "cheer", "wink", "shake_head", "bow", "hands_on_hips" })
            {
                var reply = State.Decode(new JavaScriptSerializer().Serialize(
                    new { state = phase, action = gesture, text = "<test>" }));
                Require(reply.state == phase && reply.action == gesture && reply.text == "<test>" &&
                    reply.Fps == (phase == "idle" ? 15 : 30), "Unexpected state, gesture, caption or frame rate");
            }
            foreach(var command in new[] { "stroll", "stroll-right", "wear-classic", "change-outfit", "system.shutdown" })
                Require(State.Decode("{\"action\":\""+command+"\",\"text\":\"ok\"}").action=="none",
                    "A model cannot submit native commands");
            foreach (var json in new[] { "{\"text\":\"ok\"}",
                "{\"state\":\"other\",\"action\":\"jump\",\"text\":\"ok\"}",
                "{\"state\":1,\"action\":false,\"text\":\"ok\"}" })
            {
                var reply = State.Decode(json);
                Require(reply.state == "speaking" && reply.action == "none", "Unsafe reply defaults");
            }
            string limit = new string('a', 8192);
            Require(State.Decode("{\"text\":\"" + limit + "\"}").text == limit, "Valid maximum caption rejected");
            foreach (var json in new[] { "{}", "{\"text\":null}", "{\"text\":42}", "{\"text\":\" \\t\"}",
                "{\"text\":\"" + limit + "x\"}" })
            {
                try { State.Decode(json); }
                catch (InvalidDataException) { continue; }
                throw new InvalidOperationException("Invalid caption accepted");
            }
            try { State.Decode("{\"text\":"); }
            catch (ArgumentException) { return; }
            catch (InvalidDataException) { return; }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Malformed JSON accepted");
        }

        static void CheckSimulation()
        {
            foreach (var pair in new Dictionary<string, string> {
                { "挥手", "wave" }, { "你好", "wave" }, { "HeLLo", "wave" },
                { "请举手", "raise_hand" }, { "点头", "nod" }, { "普通消息", "none" }
            })
            {
                var reply = State.Simulate(pair.Key);
                Require(reply.state == "speaking" && reply.action == pair.Value &&
                    !String.IsNullOrWhiteSpace(reply.text), "Incorrect offline response for " + pair.Value);
            }
        }

        static void CheckLogin()
        {
            string prefix = "\"" + Application.ExecutablePath + "\" ";
            string desktop = "--login-desktop=" + new string('A', 64);
            Require(Login.Owns(null), "Empty startup slot should be available");
            foreach (var option in new[] { "--login", desktop })
            {
                var expected = prefix + option;
                Require(Login.Owns(expected), "Valid startup command not recognized");
                if (expected.Length <= 260)
                    Require(Login.Command(option) == expected, "Incorrect startup executable quoting");
                else
                    RejectOption(option);
            }
            RejectOption(null);
            foreach (var option in new[] { "", "--login ", "--login\n", "--login --other",
                desktop.Substring(0, desktop.Length - 1), desktop + "A", desktop.Replace('A', 'G'), desktop + "\n" })
            {
                RejectOption(option);
                Require(!Login.Owns(prefix + option), "Unexpected startup arguments claimed");
            }
            Require(!Login.Owns("") && !Login.Owns("\"other.exe\" --login") &&
                !Login.Owns(Application.ExecutablePath + " --login"), "Unrelated startup entry claimed");
        }

        static void RejectOption(string option)
        {
            try { Login.Command(option); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Invalid startup command accepted");
        }

        static void CheckScreens()
        {
            var primary = new Rectangle(0, 0, 3840, 2160);
            var secondary = new Rectangle(-1920, -200, 1920, 1080);
            var span = Rectangle.Union(primary, secondary);
            Require(Shell.Covers(secondary, secondary) && Shell.Covers(primary, span) &&
                Shell.Covers(secondary, span), "Exact or spanning fullscreen bounds missed");
            Require(!Shell.Covers(primary, secondary) && !Shell.Covers(secondary, primary) &&
                !Shell.Covers(secondary, new Rectangle(-1920, -200, 1919, 1080)) &&
                !Shell.Covers(primary, new Rectangle(0, 0, 3840, 2120)), "Partial or other monitor counted as fullscreen");
            Require(!Shell.Covers(Rectangle.Empty, span) && !Shell.Covers(primary, Rectangle.Empty) &&
                !Shell.Covers(new Rectangle(Int32.MaxValue - 1, 0, 3, 1), primary), "Empty or overflowing bounds mishandled");
        }

        static void CheckOrigin()
        {
            Require(Stage.Local("https://amadeus.invalid/index.html") &&
                Stage.Local("https://AMADEUS.invalid:443/assets/a.js?v=2"), "Same-origin asset rejected");
            foreach (var url in new[] { null, "", "/index.html", "file:///index.html", "http://amadeus.invalid/",
                "https://amadeus.invalid:444/", "https://other.amadeus.invalid/", "https://amadeus.invalid.example/",
                "https://guest@amadeus.invalid/", "https://amadeus.invalid@other.invalid/",
                "http://127.0.0.1:18765/v1/chat", "https://other.invalid/?url=https://amadeus.invalid/" })
                Require(!Stage.Local(url), "Non-local page accepted by the origin filter");
        }
    }
}
