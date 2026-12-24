// Build with Framework64 csc /codepage:65001 /r:System.Runtime.Serialization.dll
// AssistantUpdate.cs and this file. --online reads only the two official manifests.
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;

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

    static void Main(string[] args) {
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
