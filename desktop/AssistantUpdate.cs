using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Inspect does no installation. A managed desktop can stage an offer once it is safe to restart.
internal static class AssistantUpdate {
    const string Repository = "yuejianli-z/Hextech-ARAM-Cheat-Sheet";
    const string RawManifest = "https://raw.githubusercontent.com/" + Repository + "/main/assistant-latest.json";
    // Same official file and revision. A different Raw path can recover a stale edge error.
    const string RawBranchManifest = "https://raw.githubusercontent.com/" + Repository + "/refs/heads/main/assistant-latest.json";
    const string ApiManifest = "https://api.github.com/repos/" + Repository + "/contents/assistant-latest.json?ref=main";
    static long apiRetryTicks;
    sealed class ApiCooldown : Exception { }
    internal static bool IsLimited(HttpWebResponse response) {
        return (int)response.StatusCode == 429 || (response.StatusCode == HttpStatusCode.Forbidden &&
            (response.Headers["X-RateLimit-Remaining"] == "0" || !String.IsNullOrEmpty(response.Headers["Retry-After"])));
    }
    // Only throttle the fallback API in this process. A long valid server
    // deadline must not cause retries early or block the desktop thread.
    static DateTime ApiDeadline(DateTime now,double seconds) {
        if (seconds>=(DateTime.MaxValue-now).TotalSeconds-1) return DateTime.MaxValue;
        return now.AddSeconds(seconds);
    }
    static void ExtendCooldown(long ticks) {
        for(;;) {
            long seen=Interlocked.Read(ref apiRetryTicks);
            if (seen>=ticks || Interlocked.CompareExchange(ref apiRetryTicks,ticks,seen)==seen) return;
        }
    }
    // The desktop can still reach Raw while the API quota is exhausted.
    static Version RequestBackup(Func<Uri, Version> request) {
        if (DateTime.UtcNow.Ticks < System.Threading.Interlocked.Read(ref apiRetryTicks))
            throw new ApiCooldown();
        try { return request(new Uri(ApiManifest)); }
        catch (WebException error) {
            var response = error.Response as HttpWebResponse;
            if (response != null && IsLimited(response)) {
                var now = DateTime.UtcNow;
                var until = now.AddMinutes(1);
                long seconds;
                string after = response.Headers["Retry-After"];
                DateTimeOffset retryAt;
                if (Int64.TryParse(after, out seconds) && seconds >= 60)
                    until = ApiDeadline(now,(double)seconds+1);
                else if (after != null && TryRetryDate(after, out retryAt) && retryAt.UtcDateTime > until)
                    until = ApiDeadline(now,(retryAt.UtcDateTime - now).TotalSeconds + 1);
                if (response.Headers["X-RateLimit-Remaining"] == "0" &&
                    Int64.TryParse(response.Headers["X-RateLimit-Reset"], out seconds)) {
                    var epoch = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
                    double wait = seconds - (now - epoch).TotalSeconds + 1;
                    if (wait > (until - now).TotalSeconds) until = ApiDeadline(now,wait);
                }
                ExtendCooldown(until.Ticks);
            }
            throw;
        }
    }

    [DataContract]
    sealed class Release {
        // A string member silently coerces numeric JSON on .NET Framework.
        [DataMember(Name="version", IsRequired=true)] public object Version;
        [DataMember(Name="sha256")] public object Digest;
        internal static readonly object Missing = new object();
        [OnDeserializing] void Init(StreamingContext context) { Digest = Missing; }
    }

    // The Framework reader accepts EOF after the version, even with a missing
    // closing brace. Verify one complete envelope before comparing any version.
    static void CheckEnvelope(string json) {
        string document = json.Trim(' ', '\t', '\n', '\r');
        if (document.Length < 2 || document[0] != '{') throw new InvalidDataException();
        int depth = 0;
        bool quoted = false;
        char last = '\0';
        for (int i = 0; i < document.Length; ++i) {
            char c = document[i];
            if (quoted) {
                if (c == '\\') ++i;
                else if (c == '"') quoted = false;
                else if (c < ' ') throw new InvalidDataException();
                continue;
            }
            if (c == ' ' || c == '\t' || c == '\r' || c == '\n') continue;
            if (c == '"') quoted = true;
            if (c == '{' || c == '[') ++depth;
            if (c == '}' || c == ']') {
                if (last == ',' || (--depth == 0 && i != document.Length - 1))
                    throw new InvalidDataException();
            }
            last = c;
        }
        if (quoted || depth != 0 || last != '}') throw new InvalidDataException();
    }

    const int limit = 16384;
    internal sealed class Published {
        internal readonly Version Number;
        internal readonly string Digest;
        internal Published(Version number, string digest) { Number = number; Digest = digest; }
    }
    internal static Version ReadVersion(Stream body) { return ReadResponseVersion(body, -1); }
    internal static Version ReadResponseVersion(Stream body, long declared) {
        return ReadManifest(body, declared).Number;
    }
    internal static Published ReadManifest(Stream body, long declared) {
        if (declared > limit) throw new InvalidDataException();
        var bytes = new byte[limit + 1];
        int count = 0, n;
        while (count <= limit && (n = body.Read(bytes, count, bytes.Length - count)) != 0)
            count += n;
        if (count > limit) throw new InvalidDataException();
        if (declared >= 0 && count != declared) throw new IOException("Incomplete version response");
        int offset = count >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
        CheckEnvelope(new UTF8Encoding(false,true).GetString(bytes, offset, count-offset));
        using (var data = new MemoryStream(bytes, offset, count-offset)) {
            var release = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(data);
            Version version;
            string label = release == null ? null : release.Version as string;
            if (label == null || !Version.TryParse(label, out version) ||
                version.Build < 0 || version.Revision >= 0 || version.ToString() != label)
                throw new InvalidDataException();
            var digest = release.Digest as string;
            if (release.Digest != Release.Missing && (digest == null || digest.Length != 64 ||
                !System.Text.RegularExpressions.Regex.IsMatch(digest, @"\A[0-9a-fA-F]{64}\z")))
                throw new InvalidDataException();
            return new Published(version,digest);
        }
    }

    static Version RequestVersion(Uri address) {
        return RequestManifest(address,CancellationToken.None).Number;
    }
    // No proxy credentials, signed URLs, header contents or response bodies in the log.
    sealed class ManifestTrace {
        internal readonly Stopwatch Clock = Stopwatch.StartNew();
        internal volatile string Stage = "queued", Route = "unknown";
        internal volatile int Headers = -1, Routed = -1, Remaining = -1;
        internal string Details(Uri endpoint) {
            return " {stage=" + Stage + ",path=" + (endpoint.AbsoluteUri == RawBranchManifest ? "branch" :
                endpoint.AbsoluteUri == RawManifest ? "main" : endpoint.AbsoluteUri == ApiManifest ? "contents" : "custom") +
                ",proxy=" + Route + ",routeMs=" + Routed + ",headers=" + Headers +
                (Remaining < 0 ? "" : ",quota=" + Remaining) + "}";
        }
    }
    static Published RequestManifest(Uri address, CancellationToken cancel) {
        return ReadEndpoint(address,cancel,5000,new ManifestTrace());
    }
    static Published ReadEndpoint(Uri address, CancellationToken cancel, int timeout, ManifestTrace trace) {
        cancel.ThrowIfCancellationRequested();
        var request = (HttpWebRequest)WebRequest.Create(address);
        request.Timeout = request.ReadWriteTimeout = timeout;
        request.AllowAutoRedirect = false;
        request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        request.UserAgent = "HextechAssistant-UpdateCheck";
        if (address.AbsoluteUri == ApiManifest) request.Accept = "application/vnd.github.raw+json";
        // ReadWriteTimeout only applies to a single read. Slow drips or a blocked
        // proxy lookup must not hold the button or delay the second endpoint.
        var call = Task.Run(delegate {
            trace.Stage = "proxy";
            // Use the request's own resolved service point. Do not make a separate PAC lookup.
            var route = request.ServicePoint.Address;
            trace.Route = route.Host == request.RequestUri.Host ? "target" :
                route.IsLoopback ? "local:" + route.Port : "system:" + route.Port;
            trace.Routed = (int)trace.Clock.ElapsedMilliseconds;
            trace.Stage = "headers";
            using (var response = (HttpWebResponse)request.GetResponse()) {
                trace.Headers = (int)trace.Clock.ElapsedMilliseconds;
                trace.Stage = "body";
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new InvalidDataException();
                using (var stream = response.GetResponseStream()) {
                    var result = ReadManifest(stream, response.ContentLength);
                    trace.Stage = "validated";
                    return result;
                }
            }
        });
        try {
            if (Task.WaitAny(new Task[]{call}, timeout, cancel) < 0)
                throw new WebException("Version check timed out", WebExceptionStatus.Timeout);
        } catch {
            call.ContinueWith(t => {
                var late = t.Exception.GetBaseException() as WebException;
                if (late != null && late.Response != null) late.Response.Close();
            }, TaskContinuationOptions.OnlyOnFaulted);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { request.Abort(); });
            throw;
        }
        return call.GetAwaiter().GetResult();
    }

    // Raw GitHub and the Contents API serve the same branch and file. Only
    // recover transport failures, never accept a redirect or reinterpret bad JSON.
    internal static Version FetchVersion(Uri address, Func<Uri, Version> request) {
        if (address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length > 0) throw new InvalidDataException();
        if (address.AbsoluteUri != RawManifest) return request(address);
        try { return request(address); }
        catch (WebException error) {
            // Only a bare channel negotiation error may use the existing independent HTTPS fallback.
            if (Terminal(error) && !BareChannelFailure(error)) throw;
            var http = error.Response as HttpWebResponse;
            if (http != null && http.StatusCode != HttpStatusCode.RequestTimeout &&
                (int)http.StatusCode < 500) throw;
            if (error.Response != null) error.Response.Close();
        }
        catch (IOException e) { if (Terminal(e)) throw; }
        return RequestBackup(request);
    }

    static Version PublishedVersion() { Published unused; return ReadPublishedVersion(null,out unused); }

    static void EnsureTls() {
        // The standalone .NET Framework launcher can inherit only SSL 3 / TLS 1.0.
        // Keep OS negotiation (0) and modern protocol sets unchanged.
        var protocols = ServicePointManager.SecurityProtocol;
        const SecurityProtocolType legacy = SecurityProtocolType.Ssl3 | SecurityProtocolType.Tls | SecurityProtocolType.Tls11;
        if (protocols != 0 && (protocols & ~legacy) == 0)
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
    }

    // Pin the version the player saw. Never accept a digest from another
    // manifest, a custom check endpoint or a version-only legacy manifest.
    internal static string UpgradeDigest(Version expected, Func<Uri,Published> read) {
        Published release = null;
        FetchVersion(new Uri(RawManifest), delegate(Uri endpoint) {
            release = read(endpoint);
            return release.Number;
        });
        if (release.Number != expected)
            throw new InvalidDataException("发布版本已变化，请重新检查更新。");
        if (String.IsNullOrEmpty(release.Digest))
            throw new InvalidDataException("发布清单缺少校验值，请稍后重试。");
        return release.Digest;
    }

    internal static string StageUpgrade(Version expected, string directory, Action<int> progress, CancellationToken cancel) {
        string digest;
        return StageUpgrade(expected,directory,progress,cancel,out digest,null,null);
    }
    internal static string StageUpgrade(Version expected, string directory, Action<int> progress,
                                        CancellationToken cancel, out string digest, Result offer = null, Action<string> log = null, Action<long> bytes = null) {
        digest = null;
        cancel.ThrowIfCancellationRequested();
        if (expected == null || expected.Build < 0 || expected.Revision >= 0)
            throw new InvalidDataException("更新版本无效。");
        EnsureTls();
        string pinned = offer == null ? null : offer.TakePin(expected);
        if (pinned == null) {
            try {
                pinned = UpgradeDigest(expected, uri => Recheck(uri,cancel,log));
            }
            catch (WebException error) { throw new UpdateFailure(Failure(error)); }
            catch (ApiCooldown error) { throw new UpdateFailure(Failure(error)); }
        } else if (log != null) log("update manifest verified in this check");
        string path = PackageDownload.Stage(expected,pinned,directory,progress,cancel,log,bytes);
        digest = pinned;
        return path;
    }

    internal sealed class UpdateFailure : IOException {
        internal UpdateFailure(string message) : base(message) {}
    }

    internal static bool BlockedByProtection(Exception error) {
        for (var e = error; e != null; e = e.InnerException) {
            var native = e as System.ComponentModel.Win32Exception;
            if (e.HResult == unchecked((int)0x800700E1) || e.HResult == unchecked((int)0x800700E2) ||
                (native != null && (native.NativeErrorCode == 225 || native.NativeErrorCode == 226))) return true;
        }
        return false;
    }

    // A transport exception can wrap a policy block or a certificate error.
    // Never retry these failures under a more generic IOException classification.
    internal static bool Terminal(Exception error) {
        if (BlockedByProtection(error)) return true;
        for (var e=error; e!=null; e=e.InnerException) {
            if (e is OperationCanceledException || e is UnauthorizedAccessException ||
                e is InvalidDataException || e is System.Security.SecurityException ||
                e is System.Security.Authentication.AuthenticationException ||
                e is System.Security.Cryptography.CryptographicException) return true;
            var web=e as WebException;
            if (web!=null && (web.Status==WebExceptionStatus.TrustFailure ||
                web.Status==WebExceptionStatus.RequestCanceled ||
                web.Status==WebExceptionStatus.SecureChannelFailure)) return true;
        }
        return false;
    }

    static bool BareChannelFailure(WebException error) {
        return error.Status==WebExceptionStatus.SecureChannelFailure &&
            error.InnerException==null && error.Response==null;
    }

    static bool TryRetryDate(string after, out DateTimeOffset date) {
        return DateTimeOffset.TryParseExact(after.Trim(),"r",System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal,out date);
    }

    // Retry-After is a minimum, never truncate it to fit our wait budget.
    // Only short service outages can use the existing bounded retry slots.
    internal static bool RetryDelay(WebException error, int minimum, out int delay) {
        delay=minimum;
        // A fresh HTTPS connection still uses system trust and TLS policy.
        if (BareChannelFailure(error)) return true;
        if (Terminal(error)) return false;
        var response=error.Response as HttpWebResponse;
        // A temporary GitHub DNS failure can interrupt a resume too.
        // Keep the existing retry budget and the specific DNS diagnostic on exhaustion.
        if (response==null) return error.Status==WebExceptionStatus.NameResolutionFailure ||
            error.Status==WebExceptionStatus.ProxyNameResolutionFailure || Transient(error);
        int code=(int)response.StatusCode;
        if (!(code==408 || code==500 || code==502 || code==503 || code==504)) return false;
        string after=response.Headers["Retry-After"];
        if (after==null) return true;
        var invariant=System.Globalization.CultureInfo.InvariantCulture;
        int seconds;
        const int maxWait=8000;
        if (Int32.TryParse(after.Trim(),System.Globalization.NumberStyles.None,invariant,out seconds)) {
            if (seconds>maxWait/1000) return false;
            delay=Math.Max(delay,seconds*1000);
        } else {
            DateTimeOffset date;
            if (!TryRetryDate(after,out date)) return false;
            double ms=(date-DateTimeOffset.UtcNow).TotalMilliseconds;
            if (ms>maxWait) return false;
            if (ms>delay) delay=(int)Math.Ceiling(ms);
        }
        return true;
    }

    internal static bool Transient(WebException error) {
        if (Terminal(error)) return false;
        var response = error.Response as HttpWebResponse;
        if (response != null) {
            string after = response.Headers["Retry-After"];
            if (!String.IsNullOrEmpty(after) && after != "0") return false;
            int code = (int)response.StatusCode;
            return code == 408 || code == 500 || code == 502 || code == 503 || code == 504;
        }
        switch (error.Status) {
            case WebExceptionStatus.SendFailure:
            case WebExceptionStatus.ConnectFailure:
            case WebExceptionStatus.ConnectionClosed:
            case WebExceptionStatus.ReceiveFailure:
            case WebExceptionStatus.KeepAliveFailure:
            case WebExceptionStatus.Timeout: return true;
            default: return false;
        }
    }

    internal static string ResponseStatus(WebException e) {
        var http = e.Response as HttpWebResponse;
        return http == null ? e.Status.ToString() : "HTTP" + (int)http.StatusCode;
    }

    static Published Attempt(Uri uri, CancellationToken cancel, Action<string> log, bool recheck) {
        var trace = new ManifestTrace();
        string status = "OK";
        try {
            return ReadEndpoint(uri, cancel, uri.AbsoluteUri == RawBranchManifest ? 10000 : 5000, trace);
        }
        catch (WebException e) {
            status = ResponseStatus(e);
            var response = e.Response as HttpWebResponse;
            if (response != null) {
                trace.Headers = (int)trace.Clock.ElapsedMilliseconds;
                trace.Stage = "http";
                int quota;
                if (int.TryParse(response.Headers["X-RateLimit-Remaining"],out quota)) trace.Remaining = quota;
            }
            throw;
        }
        catch (Exception e) { status = e.GetType().Name; throw; }
        finally {
            if (log != null) {
                string kind = uri.AbsoluteUri == ApiManifest ? "api" :
                    uri.AbsoluteUri == RawManifest || uri.AbsoluteUri == RawBranchManifest ? "raw" : "custom";
                string label = recheck ? "update manifest "+uri.Host+" "+status+" " : kind+"="+status+"/";
                log(label + trace.Clock.ElapsedMilliseconds + "ms" + trace.Details(uri));
            }
        }
    }

    // A late manual retry needs a new pin. Try Raw's explicit branch before falling back to Contents.
    static Published Recheck(Uri uri, CancellationToken cancel, Action<string> log) {
        int delay;
        try { return Attempt(uri,cancel,log,true); }
        catch (WebException e) {
            if (uri.AbsoluteUri != RawManifest || !RetryDelay(e,1000,out delay)) throw;
            if (e.Response != null) e.Response.Close();
        }
        if (cancel.WaitHandle.WaitOne(delay)) cancel.ThrowIfCancellationRequested();
        return Attempt(new Uri(RawBranchManifest),cancel,log,true);
    }

    static Version ReadPublishedVersion(Action<string> record, out Published trusted) {
        trusted = null;
        using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("Rune.assistant.update")) {
            if (source == null) return null;
            Uri address;
            using (var reader = new StreamReader(source)) address = new Uri(reader.ReadToEnd());
            EnsureTls();
            Published verified = null;
            bool retryRaw = false, limited = false;
            int rawDelay=1000;
            Func<Uri, Version> read = delegate(Uri endpoint) {
                try {
                    var manifest = Attempt(endpoint,CancellationToken.None,record,false);
                    if (address.AbsoluteUri == RawManifest && (endpoint.AbsoluteUri == RawManifest ||
                        endpoint.AbsoluteUri == ApiManifest || endpoint.AbsoluteUri == RawBranchManifest))
                        verified = manifest;
                    return manifest.Number;
                } catch (WebException e) {
                    if (endpoint.AbsoluteUri == RawManifest) retryRaw = RetryDelay(e,1000,out rawDelay);
                    throw;
                } catch (IOException) {
                    if (endpoint.AbsoluteUri == RawManifest) retryRaw = true;
                    throw;
                }
            };
            try {
                Version result = FetchVersion(address,read);
                trusted = verified;
                return result;
            }
            catch (ApiCooldown) { if (!retryRaw) throw; limited = true; }
            catch (WebException e) {
                var http = e.Response as HttpWebResponse;
                limited = http != null && IsLimited(http);
                if (!retryRaw || (!limited && !RetryDelay(e,rawDelay,out rawDelay))) throw;
                if (http != null) http.Close();
            }
            catch (IOException e) { if (!retryRaw || Terminal(e)) throw; }
            // One bounded retry, never replay a rate-limited Contents request.
            if (record != null) record("retry=raw delay="+rawDelay+"ms");
            Thread.Sleep(rawDelay);
            try {
                Version result = read(new Uri(RawBranchManifest));
                trusted = verified;
                return result;
            }
            catch (WebException e) {
                if (!limited || !Transient(e)) throw;
                if (e.Response != null) e.Response.Close();
                throw new ApiCooldown();
            }
        }
    }

    internal sealed class Result {
        internal readonly string Message;
        // Set only if the published release is newer than both local copies.
        internal readonly Version Available;
        internal readonly bool Failed;
        // One offer, one immediate staging attempt. No disk cache or global last-known hash.
        Published pin;
        Stopwatch age;
        internal void Remember(Published manifest) {
            if (manifest != null && manifest.Number == Available && !String.IsNullOrEmpty(manifest.Digest)) {
                pin = manifest;
                age = Stopwatch.StartNew();
            }
        }
        internal string TakePin(Version version) {
            var value = Interlocked.Exchange(ref pin,null);
            if (value == null || value.Number != version || age.ElapsedMilliseconds >= 60000) return null;
            return value.Digest;
        }
        internal Result(string message, Version available = null, bool failed = false) {
            Message = message;
            Available = available;
            Failed = failed;
        }
    }

    internal static Result Compare(Version current, Version linked, Version published) {
        if (published != null && published > current && (linked == null || published > linked))
            return new Result("发现新版 " + published, published);
        if (linked != null && linked > current)
            return new Result("本机已有新版 " + linked + "，退出后从开始菜单重新打开");
        if (published == null) return new Result("当前版本 " + current + "  ·  暂未开通在线更新");
        return new Result(current == published ? current + " 已是最新版" : "当前版本 " + current + " 高于发布版 " + published);
    }

    internal static string Describe(Version current, Version linked, Version published) {
        return Compare(current, linked, published).Message;
    }

    internal static string Failure(Exception error) {
        if (error is ApiCooldown) return "GitHub 备用接口仍在限流，请稍后重试";
        var web = error as WebException;
        if (web != null) {
            using (var response = web.Response as HttpWebResponse) {
                if (response != null) {
                    if (response.StatusCode == HttpStatusCode.ProxyAuthenticationRequired)
                        return "代理要求身份验证，请检查系统代理";
                    if (IsLimited(response))
                        return "GitHub 请求次数已达上限，请稍后重试";
                    return "读取版本清单失败（HTTP " + (int)response.StatusCode + "）";
                }
            }
            if (web.Status == WebExceptionStatus.Timeout) return "检查超时，请稍后重试";
            if (web.Status == WebExceptionStatus.SecureChannelFailure || web.Status == WebExceptionStatus.TrustFailure)
                return "GitHub 安全连接失败";
            if (web.Status == WebExceptionStatus.NameResolutionFailure) return "无法解析 GitHub 地址，请检查网络";
            if (web.Status == WebExceptionStatus.ProxyNameResolutionFailure) return "无法解析代理地址，请检查系统代理";
            return "无法连接 GitHub\n请检查网络";
        }
        if (error is InvalidDataException || error is SerializationException ||
            error is DecoderFallbackException || error is System.Xml.XmlException) return "版本清单格式错误";
        if (error is IOException) return "连接中断，请稍后重试";
        return "检查失败，请稍后重试";
    }

    internal static Result Unavailable(Version current, Version linked, Exception error) {
        string failure = Failure(error); // Also disposes any HTTP error response.
        if (linked != null && linked > current) failure = "本机已绑定 " + linked + "\n" + failure;
        return new Result(failure, null, true);
    }
    internal static Result Inspect(string label) { return InspectWithLog(label, null); }
    internal static Result InspectWithLog(string label, Action<string> record) {
        Version current;
        if (!Version.TryParse(label, out current)) return new Result("预览版暂不支持检查更新");
        Version linked = null;
        try { linked = LeagueAutoStart.LinkedVersion(); }
        catch (Exception) { /* A missing or inaccessible linkage must not prevent online checks. */ }
        try {
            Published trusted;
            var result = Compare(current, linked, ReadPublishedVersion(record,out trusted));
            result.Remember(trusted);
            return result;
        }
        catch (Exception error) { return Unavailable(current, linked, error); }
    }

    internal static string Check(string label) { return Inspect(label).Message; }
}

// Offline-testable staging only. The caller owns a private, empty directory,
// schedules this synchronous method off the UI thread and promotes on success.
internal static partial class PackageDownload {
    const string Releases = "https://github.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/releases/download/v";
    const long MaxBytes = 512L * 1024 * 1024;
    const int MaxRedirects = 3;
    const int BufferSize = 65536;

    internal static string Stage(Version expected, string sha256, string directory, Action<int> progress, CancellationToken cancel, Action<string> log = null, Action<long> bytes = null) {
        return StageCore(expected, sha256, directory, progress, cancel, Fetch, log, bytes);
    }

    sealed class Reply : IDisposable {
        internal int Status;
        internal string Location, Encoding, Range;
        internal long Length;
        internal Stream Body;
        internal HttpWebResponse Response;
        internal CancellationTokenRegistration Abort;
        public void Dispose() {
            try { if (Body != null) Body.Dispose(); }
            finally {
                try { if (Response != null) Response.Close(); }
                finally { Abort.Dispose(); }
            }
        }
    }

    static HttpWebRequest Request(Uri uri, long offset = 0) {
        var req = (HttpWebRequest)WebRequest.Create(uri);
        req.Method = "GET";
        req.AllowAutoRedirect = false;
        if (offset > 0) req.AddRange(offset);
        req.AutomaticDecompression = DecompressionMethods.None;
        req.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        req.UserAgent = "HextechAssistant-Update";
        req.Accept = "application/octet-stream";
        req.Timeout = req.ReadWriteTimeout = 30000;
        req.KeepAlive = false;
        return req;
    }

    // Abort cannot unblock synchronous system proxy discovery. Resolve only
    // this request's route off-thread, never send or touch staging on that
    // worker. Hold the slot until discovery really returns, even after exit.
    static readonly SemaphoreSlim RouteSlot = new SemaphoreSlim(1,1);
    static void ResolveRoute(HttpWebRequest req, CancellationToken token) {
        if (req.Proxy == null) return;
        var clock = Stopwatch.StartNew();
        int budget = req.Timeout;
        if (!RouteSlot.Wait(budget,token))
            throw new WebException("Proxy lookup timed out", WebExceptionStatus.Timeout);
        Task<ServicePoint> route;
        try {
            route = Task.Run(delegate {
                try {
                    token.ThrowIfCancellationRequested();
                    return req.ServicePoint;
                } finally { RouteSlot.Release(); }
            });
        } catch { RouteSlot.Release(); throw; }
        try {
            int left = (int)Math.Max(0,budget-clock.ElapsedMilliseconds);
            if (Task.WaitAny(new Task[]{route},left,token)<0)
                throw new WebException("Proxy lookup timed out", WebExceptionStatus.Timeout);
        } catch {
            route.ContinueWith(t => {
                var late = t.Exception.GetBaseException() as WebException;
                if (late != null && late.Response != null) late.Response.Close();
            }, TaskContinuationOptions.OnlyOnFaulted);
            throw;
        }
        route.GetAwaiter().GetResult();
        token.ThrowIfCancellationRequested();
        long remaining = budget-clock.ElapsedMilliseconds;
        if (remaining<=0) throw new WebException("Proxy lookup timed out", WebExceptionStatus.Timeout);
        req.Timeout = (int)remaining;
    }

    static Reply Fetch(Uri uri, CancellationToken token, long offset) {
        var req = Request(uri,offset);
        ResolveRoute(req,token);
        var reply = new Reply();
        try {
            reply.Abort = token.Register(delegate {
                ThreadPool.QueueUserWorkItem(delegate { req.Abort(); });
            });
            token.ThrowIfCancellationRequested();
            try { reply.Response = (HttpWebResponse)req.GetResponse(); }
            catch (WebException error) {
                var refusal = error.Response as HttpWebResponse;
                if (offset<=0 || refusal==null || (int)refusal.StatusCode!=416 ||
                    refusal.Headers["Retry-After"]!=null || AssistantUpdate.Terminal(error)) throw;
                reply.Response = refusal;
            }
            var response = reply.Response;
            reply.Status = (int)response.StatusCode;
            reply.Location = response.Headers[HttpResponseHeader.Location];
            reply.Length = response.ContentLength;
            reply.Encoding = response.ContentEncoding;
            reply.Range = response.Headers[HttpResponseHeader.ContentRange];
            if (reply.Status == 200 || reply.Status == 206) reply.Body = response.GetResponseStream();
            return reply;
        } catch {
            reply.Dispose();
            throw;
        }
    }

    static Uri Redirect(string location) {
        Uri next;
        // Check the raw authority too. Reject ambiguous slashes, userinfo,
        // port changes, trailing dots and encoded or lookalike host names.
        if (String.IsNullOrEmpty(location) || location.IndexOf('\\') >= 0 ||
            location.IndexOf('#') >= 0 || !Uri.TryCreate(location, UriKind.Absolute, out next) ||
            next.Scheme != Uri.UriSchemeHttps || next.UserInfo.Length != 0 || next.Port != 443 ||
            (next.Host != "release-assets.githubusercontent.com" && next.Host != "objects.githubusercontent.com") ||
            !location.StartsWith("https://" + next.Host + "/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("更新下载地址无效。");
        return next;
    }

    // Only interruptions while reading the network stream may resume. A failed
    // disk write, policy block or integrity check is terminal for this attempt.
    sealed class Interrupted : IOException {
        internal Interrupted(Exception inner) : base("下载连接中断。",inner) {}
    }

    static long ExpectedSize(Reply reply, long offset, long previous) {
        if (reply.Body == null || reply.Length < -1 || reply.Length == 0 || reply.Length > MaxBytes ||
            (!String.IsNullOrEmpty(reply.Encoding) && !String.Equals(reply.Encoding,"identity",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("更新文件长度或格式无效。");
        if (reply.Status == 200 && String.IsNullOrEmpty(reply.Range)) {
            if (previous > 0 && reply.Length > 0 && previous != reply.Length)
                throw new InvalidDataException("更新包长度已变化。");
            return reply.Length > 0 ? reply.Length : previous;
        }
        if (reply.Status != 206 || offset <= 0 || String.IsNullOrEmpty(reply.Range) || reply.Range.Length > 90)
            throw new InvalidDataException("更新下载响应异常，HTTP " + reply.Status);
        var range = System.Text.RegularExpressions.Regex.Match(reply.Range,
            @"\Abytes ([0-9]{1,12})-([0-9]{1,12})/([0-9]{1,12})\z",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        long start, end, size;
        if (!range.Success || !Int64.TryParse(range.Groups[1].Value,out start) ||
            !Int64.TryParse(range.Groups[2].Value,out end) || !Int64.TryParse(range.Groups[3].Value,out size) ||
            start != offset || end < start || end != size-1 || size > MaxBytes ||
            (previous > 0 && size != previous) || (reply.Length > 0 && size-start != reply.Length))
            throw new InvalidDataException("更新包分段信息不匹配。");
        return size;
    }

    static void Copy(Reply reply, FileStream file, SHA256 hash, long size, Action<int> progress,
                     Action<long> bytes, CancellationToken token) {
        long total = file.Position;
        int last = size > 0 ? (int)(total*100/size) : 0;
        long next = total + 256*1024;
        var buffer = new byte[BufferSize];
        for (;;) {
            token.ThrowIfCancellationRequested();
            int count;
            try { count = reply.Body.Read(buffer, 0, buffer.Length); }
            catch (IOException error) {
                if (AssistantUpdate.Terminal(error)) throw;
                throw new Interrupted(error);
            }
            token.ThrowIfCancellationRequested();
            if (count == 0) break;
            total += count;
            if (total > MaxBytes || (size > 0 && total > size))
                throw new InvalidDataException("更新文件过大或响应长度错误。");
            file.Write(buffer, 0, count);
            hash.TransformBlock(buffer, 0, count, null, 0);
            if (progress != null && size > 0) {
                int percent = Math.Min(99, (int)(total * 100 / size));
                if (percent > last) progress(last = percent);
            } else if (bytes != null && size < 0 && total >= next) {
                bytes(total);
                next = total + 256*1024;
            }
        }
        if (total == 0 || (size > 0 && total < size)) throw new Interrupted(null);
    }

    static void CheckVersion(string path, string version) {
        var info = FileVersionInfo.GetVersionInfo(path);
        if (info.ProductName != "海斗小抄" || info.ProductVersion != version || info.FileVersion != version + ".0")
            throw new InvalidDataException("下载的程序或版本不匹配。");
    }

    // Start each retry at the pinned release. Redirect URLs are temporary.
    // The open file and incremental hash are private to this single update.
    static Reply OpenBody(Uri uri, long offset, CancellationToken token,
                          Func<Uri,CancellationToken,long,Reply> fetch, Action<string> log) {
        for (int redirects = 0; ; ++redirects) {
            token.ThrowIfCancellationRequested();
            var clock = Stopwatch.StartNew();
            Reply reply = null;
            try {
                reply = fetch(uri, token, offset);
                int code = reply.Status;
                if (log != null) log("update file " + uri.Host + " HTTP" + code + " " + clock.ElapsedMilliseconds + "ms offset=" + offset);
                if (code == 200 || code == 206 || (offset > 0 && code == 416)) {
                    var body = reply;
                    reply = null;
                    return body;
                }
                if ((code == 301 || code == 302 || code == 303 || code == 307 || code == 308) && redirects < MaxRedirects)
                    uri = Redirect(reply.Location);
                else throw new InvalidDataException("更新下载响应异常，HTTP " + code);
            } catch (WebException error) {
                if (log != null) log("update file " + uri.Host + " " + AssistantUpdate.ResponseStatus(error) + " " + clock.ElapsedMilliseconds + "ms");
                throw;
            } finally { if (reply != null) reply.Dispose(); }
        }
    }

    static string StageCore(Version expected, string digest, string directory, Action<int> progress,
                            CancellationToken cancel, Func<Uri,CancellationToken,long,Reply> fetch, Action<string> log = null, Action<long> bytes = null) {
        cancel.ThrowIfCancellationRequested();
        if (expected == null || expected.Build < 0 || expected.Revision >= 0 ||
            expected.Major > 65535 || expected.Minor > 65535 || expected.Build > 65535 ||
            digest == null || digest.Length != 64 ||
            !System.Text.RegularExpressions.Regex.IsMatch(digest, @"\A[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("更新清单缺少有效版本或校验值。");
        directory = Path.GetFullPath(directory);
        if ((File.GetAttributes(directory) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != FileAttributes.Directory)
            throw new IOException("更新暂存目录无效。");
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            throw new IOException("更新暂存目录必须为空。");
        string version = expected.ToString(), name = "HextechAssistant-" + version + ".exe";
        string path = Path.Combine(directory, name);
        Uri uri = new Uri(Releases + version + "/" + name);
        bool created = false, verified = false;
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel)) {
            // Allow slow but progressing transfers. Every request and synchronous
            // read is still bounded to 30s, with a separate overall deadline.
            limit.CancelAfter(TimeSpan.FromHours(2));
            var token = limit.Token;
            try {
                if (progress != null) progress(0);
                long size = -1;
                var elapsed = Stopwatch.StartNew();
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                                                 BufferSize, FileOptions.SequentialScan)) {
                    created = true;
                    using (var hash = SHA256.Create()) {
                        for (int attempt = 0; ; ++attempt) {
                            token.ThrowIfCancellationRequested();
                            string why;
                            int delay=1000*(attempt+1);
                            try {
                                using (var reply = OpenBody(uri,file.Position,token,fetch,log)) {
                                    // Some proxies reject Range outright. Spend the next
                                    // existing retry on a clean GET with the same pinned digest.
                                    if (reply.Status != 416) size = ExpectedSize(reply, file.Position, size);
                                    if ((reply.Status == 200 || reply.Status == 416) && file.Position != 0) {
                                        file.SetLength(0);
                                        file.Position = 0;
                                        hash.Initialize();
                                        if (progress != null) progress(0);
                                        if (log != null) log("update file full restart HTTP" + reply.Status);
                                    }
                                    if (reply.Status == 416)
                                        throw new Interrupted(new IOException("HTTP 416"));
                                    Copy(reply,file,hash,size,progress,bytes,token);
                                }
                                break;
                            } catch (WebException error) {
                                if (attempt >= 2 || !AssistantUpdate.RetryDelay(error,delay,out delay)) throw;
                                why = AssistantUpdate.ResponseStatus(error);
                                if (error.Response != null) error.Response.Close();
                            } catch (Interrupted error) {
                                why = error.InnerException == null ? "early-eof" : "read-io";
                                if (attempt >= 2)
                                    throw new AssistantUpdate.UpdateFailure(error.InnerException is TimeoutException ||
                                        (error.InnerException is WebException && ((WebException)error.InnerException).Status==WebExceptionStatus.Timeout)
                                        ? "下载超时，请稍后重试" : "下载中断，已保留当前版本");
                            }
                            if (log != null) log("update retry " + (attempt+1) + " reason=" + why + " delayMs=" + delay + " received=" + file.Position + " elapsedMs=" + elapsed.ElapsedMilliseconds);
                            if (token.WaitHandle.WaitOne(delay)) token.ThrowIfCancellationRequested();
                        }
                        hash.TransformFinalBlock(new byte[0],0,0);
                        if (!String.Equals(BitConverter.ToString(hash.Hash).Replace("-",""),digest,StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("更新文件校验失败。");
                    }
                    file.Flush(true);
                    if (log != null) log("update file verified bytes=" + file.Position + " elapsedMs=" + elapsed.ElapsedMilliseconds);
                }
                token.ThrowIfCancellationRequested();
                CheckVersion(path,version);
                token.ThrowIfCancellationRequested();
                if (progress != null) progress(100);
                token.ThrowIfCancellationRequested();
                verified = true;
                return path;
            } catch (Exception error) {
                var web = error as WebException;
                string networkMessage = null;
                if (web != null) {
                    var http = web.Response as HttpWebResponse;
                    if (http != null) {
                        using (http) networkMessage = AssistantUpdate.IsLimited(http) ? "GitHub 限流，请稍后重试" :
                            "下载失败，HTTP " + (int)http.StatusCode;
                    } else if (web.Status==WebExceptionStatus.Timeout) networkMessage="下载超时，请稍后重试";
                    else if (AssistantUpdate.Transient(web)) networkMessage = "下载连接中断，请重试";
                    else networkMessage = AssistantUpdate.Failure(web);
                }
                cancel.ThrowIfCancellationRequested();
                if (token.IsCancellationRequested) throw new TimeoutException("更新下载超时。");
                if (web != null && !AssistantUpdate.BlockedByProtection(web)) throw new AssistantUpdate.UpdateFailure(networkMessage);
                throw;
            } finally {
                if (created && !verified) {
                    try { File.Delete(path); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }
}
