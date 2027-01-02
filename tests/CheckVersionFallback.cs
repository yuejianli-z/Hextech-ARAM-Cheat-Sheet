// Build with Framework64 csc /codepage:65001 /r:System.Runtime.Serialization.dll
// AssistantUpdate.cs and this file. --online reads only the two official manifests.
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;

[assembly: AssemblyProduct("海斗小抄")]
[assembly: AssemblyInformationalVersion("0.2.47")]
[assembly: AssemblyFileVersion("0.2.47.0")]

static class LeagueAutoStart {
    internal static Version LinkedVersion() { return null; }
}

static class CheckVersionFallback {
    static readonly Uri Raw = new Uri("https://raw.githubusercontent.com/yuejianli-z/Hextech-ARAM-Cheat-Sheet/main/assistant-latest.json");
    static readonly Uri Api = new Uri("https://api.github.com/repos/yuejianli-z/Hextech-ARAM-Cheat-Sheet/contents/assistant-latest.json?ref=main");
    static readonly Version Published = new Version(0, 1, 88);
    static int checks;

    static void Check(bool passed, string name) {
        if (!passed) throw new Exception(name);
        checks++;
    }

    static void Throws<T>(Action action, string name) where T : Exception {
        try { action(); }
        catch (T) { checks++; return; }
        throw new Exception(name);
    }

    static Version Read(string json) {
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json))) return AssistantUpdate.ReadVersion(stream);
    }

    static int Main(string[] args) {
        try { Run(args); return 0; }
        catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }

    static void Run(string[] args) {
        int calls = 0;
        var v = AssistantUpdate.FetchVersion(Raw, u => {
            calls++;
            Check(u == Raw, "raw first");
            return Read("{\"version\":\"0.1.88\"}");
        });
        Check(v == Published && calls == 1, "no extra request after success");
        foreach (var error in new Exception[] {
            new WebException("timeout", WebExceptionStatus.Timeout),
            new WebException("dns", WebExceptionStatus.NameResolutionFailure),
            new WebException("tls", WebExceptionStatus.SecureChannelFailure),
            new IOException("broken stream")
        }) {
            calls = 0;
            v = AssistantUpdate.FetchVersion(Raw, u => {
                calls++;
                if (u == Raw) throw error;
                Check(u == Api, "pinned fallback");
                return Read("{\"version\":\"0.1.88\"}");
            });
            Check(calls == 2 && v == Published, "recover exactly once");
        }
        calls = 0;
        Throws<WebException>(() => AssistantUpdate.FetchVersion(Raw, u => {
            calls++;
            throw new WebException("timeout", WebExceptionStatus.Timeout);
        }), "offline error");
        Check(calls == 2, "no endless retry");
        calls = 0;
        Throws<InvalidDataException>(() => AssistantUpdate.FetchVersion(Raw, u => {
            calls++;
            return Read("{\"version\":\"0.1.088\"}");
        }), "invalid version");
        Throws<SerializationException>(() => AssistantUpdate.FetchVersion(Raw, u => {
            calls++;
            return Read("{}");
        }), "missing version");
        Throws<InvalidDataException>(() => AssistantUpdate.FetchVersion(Raw, u => {
            calls++;
            return Read(new string('x', 16385));
        }), "oversized manifest");
        Check(calls == 3, "no second opinion on invalid data");
        Throws<InvalidDataException>(() => AssistantUpdate.FetchVersion(Raw, u => {
            if (u == Raw) throw new WebException("connection reset");
            return Read("{\"version\":\"0.1.88.1\"}");
        }), "bad fallback rejected");
        calls = 0;
        foreach (var url in new[] { "http://example.org/", "https://user@example.org/" })
            Throws<InvalidDataException>(() => AssistantUpdate.FetchVersion(new Uri(url), u => {
                calls++;
                return Published;
            }), "unsafe URL");
        Check(calls == 0, "before making a request");
        Throws<WebException>(() => AssistantUpdate.FetchVersion(new Uri("https://example.org/manifest"), u => {
            calls++;
            throw new WebException("custom");
        }), "unrelated manifest should not use our API");
        Check(calls == 1, "custom manifest");
        Check(AssistantUpdate.Compare(new Version(0,1,87), null, v).Available == Published, "offer newer");
        Check(AssistantUpdate.Compare(Published, null, v).Available == null, "no equal");
        Check(AssistantUpdate.Compare(new Version(0,1,87), Published, v).Available == null, "linked");
        Check(AssistantUpdate.Failure(new WebException("", WebExceptionStatus.NameResolutionFailure)).Contains("解析"), "DNS hint");
        Check(AssistantUpdate.Failure(new WebException("", WebExceptionStatus.ProxyNameResolutionFailure)).Contains("代理"), "proxy hint");
        int delay;
        Check(AssistantUpdate.RetryDelay(new WebException("", WebExceptionStatus.NameResolutionFailure),1000,out delay)
            && delay==1000,"temporary DNS failure should use the normal retry budget");
        Check(!AssistantUpdate.RetryDelay(new WebException("", WebExceptionStatus.TrustFailure),1000,out delay),"certificate failure is terminal");
        Check(!AssistantUpdate.RetryDelay(new WebException("", WebExceptionStatus.RequestCanceled),1000,out delay),"cancellation is terminal");
        Check(AssistantUpdate.RetryDelay(new WebException("", WebExceptionStatus.ProxyNameResolutionFailure),1000,out delay),"temporary proxy DNS");
        Check(AssistantUpdate.RetryDelay(new WebException("", WebExceptionStatus.SecureChannelFailure),1000,out delay),"bare TLS negotiation");
        Check(!AssistantUpdate.RetryDelay(new WebException("",new System.Security.Authentication.AuthenticationException(),WebExceptionStatus.SecureChannelFailure,null),1000,out delay),"TLS authentication is terminal");
        Check(!AssistantUpdate.RetryDelay(new WebException("",new WebException("",WebExceptionStatus.TrustFailure),WebExceptionStatus.ReceiveFailure,null),1000,out delay),"wrapped trust failure is terminal");
        Check(PackageDownload.TestDnsRecovery(true),"restart after range refusal");
        Check(PackageDownload.TestDnsRecovery(),"resumed after DNS interruption");
        Console.WriteLine("offline checks passed: " + checks);
        if (Array.IndexOf(args, "--online") < 0) return;
        var method = typeof(AssistantUpdate).GetMethod("RequestVersion", BindingFlags.NonPublic | BindingFlags.Static);
        var fetch = (Func<Uri,Version>)Delegate.CreateDelegate(typeof(Func<Uri,Version>), method);
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var current = AssistantUpdate.FetchVersion(Raw, fetch);
        var recovered = AssistantUpdate.FetchVersion(Raw, u => {
            if (u == Raw) throw new WebException("simulated timeout", WebExceptionStatus.Timeout);
            return fetch(u);
        });
        Console.WriteLine("online: primary path=" + current + ", simulated raw timeout + live API=" + recovered);
        Check(current == recovered, "versions differ");
    }
}

// Simulate a dropped transfer followed by a temporary GitHub DNS failure.
// The test executable itself supplies the fixture for the version and SHA checks.
internal static partial class PackageDownload {
    internal static bool TestDnsRecovery(bool refuseRange=false) {
        byte[] payload=File.ReadAllBytes(Assembly.GetExecutingAssembly().Location);
        string digest;
        using(var hash=System.Security.Cryptography.SHA256.Create())
            digest=BitConverter.ToString(hash.ComputeHash(payload)).Replace("-","");
        string directory=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
        int calls=0;
        try {
            string staged=StageCore(new Version(0,2,47),digest,directory,null,System.Threading.CancellationToken.None,
                (url,token,offset)=>{
                    calls++;
                    if (url.Host!="github.com" || offset!=(calls==1 || (calls==3 && refuseRange)?0:128)) throw new Exception("wrong host or offset");
                    if (calls==1) return new Reply {Status=200,Length=payload.Length,Body=new MemoryStream(payload,0,128)};
                    if (calls==2 && refuseRange) return new Reply{Status=416};
                    if (calls==3 && refuseRange) return new Reply{Status=200,Length=payload.Length,Body=new MemoryStream(payload)};
                    if (calls==2) throw new WebException("",WebExceptionStatus.NameResolutionFailure);
                    return new Reply {Status=206,Length=payload.Length-offset,
                        Range="bytes 128-"+(payload.Length-1)+"/"+payload.Length,
                        Body=new MemoryStream(payload,128,payload.Length-128)};
                });
            return calls==3 && new FileInfo(staged).Length==payload.Length;
        } finally {
            File.Delete(Path.Combine(directory,"HextechAssistant-0.2.47.exe"));
            Directory.Delete(directory);
        }
    }
}
