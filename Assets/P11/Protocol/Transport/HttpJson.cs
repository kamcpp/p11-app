// P11's REST API over HTTPS (JSON): its error body `{"error": {"code", "message"}}` an ApiException.
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace P11.Protocol.Transport
{
    public static class HttpJson
    {
        /// <summary>A call wholly on a worker thread: connecting (a TLS handshake included) never holds the caller's.</summary>
        public static Task<JToken> Send(HttpClient http, HttpMethod method, string url, string token, JToken body = null) =>
            Task.Run(() => SendHere(http, method, url, token, body));

        static async Task<JToken> SendHere(HttpClient http, HttpMethod method, string url, string token, JToken body)
        {
            var req = new HttpRequestMessage(method, url);
            if (body != null) req.Content = new StringContent(body.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json");
            if (!string.IsNullOrEmpty(token)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await http.SendAsync(req).ConfigureAwait(false);
            var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                string code = "http", message = $"HTTP {(int)resp.StatusCode}";
                try
                {
                    var e = JObject.Parse(text)["error"];
                    code = (string)e?["code"] ?? code;
                    message = (string)e?["message"] ?? message;
                }
                catch (Newtonsoft.Json.JsonException) { }
                throw new ApiException((int)resp.StatusCode, code, message);
            }
            return string.IsNullOrWhiteSpace(text) ? JValue.CreateNull() : JToken.Parse(text);
        }

        public static async Task<byte[]> Bytes(HttpClient http, string url, string token)
        {
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(token)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await http.SendAsync(req).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) throw new ApiException((int)resp.StatusCode, "http", $"HTTP {(int)resp.StatusCode}");
            return await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }
    }
}
