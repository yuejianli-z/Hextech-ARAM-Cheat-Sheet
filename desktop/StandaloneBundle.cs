using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

// A single public EXE. Its immutable, versioned resources are prepared privately.
internal static class StandaloneBundle {
    static readonly string[] Required = {
        @"runtime\python\pythonw.exe", @"runtime\python\python.exe", @"runtime\node\node.exe",
        @"mvp\vision\desktop_backend.py", @"mvp\vision\start.py", @"mvp\data\winrate.json",
        @"mvp\vision\watch_slots.py", @"mvp\vision\live_advisor.py", @"mvp\vision\overlay.py",
        @"mvp\vision\game_states.py", @"mvp\advise.js", @"mvp\data\mvp-data.json"
    };

    internal static string Ensure() {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string temp = Path.GetTempPath();
        return Prepare(Assembly.GetExecutingAssembly(), new[] {
            Path.Combine(local, @"HextechRuneAssistant\bundles"),
            Path.Combine(temp, @"HextechRuneAssistant\bundles"),
            Path.Combine(local, "Hextech"),
            Path.Combine(temp, "Hextech")
        });
    }

    static string PayloadId(Assembly assembly) {
        string id;
        using (var stream = assembly.GetManifestResourceStream("Rune.payload.id")) {
            if (stream == null) throw BadPayload("缺少资源校验值");
            using (var reader = new StreamReader(stream, Encoding.UTF8)) id = reader.ReadToEnd().Trim();
        }
        if (id.Length != 64 || id.Trim("0123456789abcdef".ToCharArray()).Length != 0)
            throw BadPayload("资源校验值格式有误");
        return id;
    }

    // The second instance and the local publisher never enter the normal extraction path.
    // Check before copying the EXE or changing an existing login task.
    internal static void VerifyForInstall() {
        Assembly assembly = Assembly.GetExecutingAssembly();
        using (var payload = assembly.GetManifestResourceStream("Rune.payload.zip")) {
            if (payload == null) throw BadPayload("缺少内置资源");
            VerifyPayload(payload, PayloadId(assembly));
            RequiredSizes(payload);
        }
    }

    internal static string Prepare(Assembly assembly, string[] parents) {
        using (var payload = assembly.GetManifestResourceStream("Rune.payload.zip")) {
            if (payload == null) {
                string portable = Path.Combine(Path.GetDirectoryName(assembly.Location), "_internal");
                if (HasRequiredFiles(portable)) return portable;
                throw new IOException("运行资源不完整。请先解压整个 ZIP，再从解压后的文件夹启动助手。");
            }
            string id = PayloadId(assembly);

            bool verified = false;
            Dictionary<string, long> sizes = null;
            var failures = new List<Exception>();
            var notes = new List<string>();
            foreach (string parent in parents) {
                string stage = null;
                try {
                    string home = Path.GetFullPath(parent);
                    string final = Path.Combine(home, "r6-" + id.Substring(0, 20));
                    if (IsComplete(final, id, payload, ref sizes)) return final;
                    if (!verified) { VerifyPayload(payload, id); verified = true; }
                    if (sizes == null) sizes = RequiredSizes(payload);
                    Directory.CreateDirectory(home);
                    // Keep the staging path shorter than the installed path on legacy Windows.
                    string candidate = Path.Combine(home, ".p-" + ShortId());
                    if (Directory.Exists(candidate) || File.Exists(candidate)) throw new IOException("解压临时目录已被占用。");
                    Directory.CreateDirectory(candidate);
                    stage = candidate;
                    Extract(payload, stage, assembly.Location, id);
                    CheckExtracted(stage, sizes);
                    File.WriteAllText(Path.Combine(stage, ".complete"), id, new UTF8Encoding(false));
                    if (!HasMarker(stage, id)) throw new IOException("无法保存运行资源的完成标记。");
                    if (IsComplete(final, id, payload, ref sizes)) return final;
                    if (Directory.Exists(final)) {
                        Directory.Move(final, Path.Combine(home, ".old-" + ShortId()));
                    }
                    Directory.Move(stage, final);
                    stage = null;
                    return final;
                } catch (InvalidDataException) { throw; }
                  catch (Exception error) {
                    if (!(error is IOException) && !(error is UnauthorizedAccessException)) throw;
                    failures.Add(new IOException(parent, error));
                    string note = Describe(error);
                    if (!notes.Contains(note)) notes.Add(note);
                } finally {
                    if (stage != null) DiscardStage(stage);
                }
            }
            throw new IOException("首次启动未能解压运行资源。\r\n" +
                String.Join(" / ", notes.ToArray()), new AggregateException(failures));
        }
    }

    static string ShortId() { return Guid.NewGuid().ToString("N").Substring(0, 12); }

    static InvalidDataException BadPayload(string detail) {
        return new InvalidDataException("安装包校验失败（" + detail +
            "）。请从项目发布页重新下载带版本号的 EXE，等下载完成后再打开。");
    }

    static bool HasMarker(string folder, string id) {
        string marker = Path.Combine(folder, ".complete");
        return File.Exists(marker) && File.ReadAllText(marker).Trim() == id;
    }

    // Read only the central directory on a warm launch. A cache marker survives
    // truncation of individual files and cannot establish their expected sizes.
    static Dictionary<string, long> RequiredSizes(Stream payload) {
        var sizes = new Dictionary<string, long>();
        payload.Position = 0;
        using (var archive = new ZipArchive(payload, ZipArchiveMode.Read, true)) {
            foreach (string file in Required) {
                var entry = archive.GetEntry(file.Replace('\\', '/'));
                if (entry == null || entry.Length <= 0) throw BadPayload("缺少有效的 " + file);
                sizes.Add(file, entry.Length);
            }
        }
        return sizes;
    }

    static string FileIssue(string folder, Dictionary<string, long> sizes) {
        foreach (var item in sizes) {
            var file = new FileInfo(Path.Combine(folder, item.Key));
            if (!file.Exists) return "找不到 " + item.Key;
            if (file.Length != item.Value) return item.Key + " 大小异常";
        }
        return null;
    }

    static bool IsComplete(string folder, string id, Stream payload, ref Dictionary<string, long> sizes) {
        if (!HasMarker(folder, id)) return false;
        if (sizes == null) sizes = RequiredSizes(payload);
        string issue = FileIssue(folder, sizes);
        if (issue == null) return true;
        Program.Log("bundle cache repair: " + issue);
        return false;
    }

    static void CheckExtracted(string folder, Dictionary<string, long> sizes) {
        string issue = FileIssue(folder, sizes);
        if (issue == null) return;
        // Allow a short delay for filesystem filters before reporting a loss.
        System.Threading.Thread.Sleep(250);
        issue = FileIssue(folder, sizes);
        if (issue != null)
            throw new InvalidDataException("安装包已通过校验，解压后" + issue +
                "。请查看系统保护历史记录和启动日志。");
    }

    static bool HasRequiredFiles(string folder) {
        foreach (string file in Required) {
            var entry = new FileInfo(Path.Combine(folder, file));
            if (!entry.Exists || entry.Length == 0) return false;
        }
        return true;
    }

    static void VerifyPayload(Stream payload, string id) {
        payload.Position = 0;
        string digest;
        using (var hash = SHA256.Create())
            digest = BitConverter.ToString(hash.ComputeHash(payload)).Replace("-", "").ToLowerInvariant();
        if (digest != id) throw BadPayload("内置资源 SHA-256 不匹配");
    }

    static void Extract(Stream payload, string stage, string exe, string id) {
        string prefix = stage + Path.DirectorySeparatorChar;
        payload.Position = 0;
        using (var archive = new ZipArchive(payload, ZipArchiveMode.Read, true)) {
            foreach (var entry in archive.Entries) {
                if (!entry.FullName.StartsWith("runtime/python/", StringComparison.Ordinal) ||
                    entry.FullName.StartsWith("runtime/python/Lib/", StringComparison.Ordinal)) continue;
                string target = Path.GetFullPath(Path.Combine(stage, entry.FullName.Replace('/', Path.DirectorySeparatorChar)));
                if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw BadPayload("资源路径无效");
                if (String.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (var source = entry.Open())
                using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None)) source.CopyTo(output);
                if (new FileInfo(target).Length != entry.Length)
                    throw new IOException("写入运行资源后大小异常（" + entry.FullName + "）。");
            }
        }
        string root = Path.Combine(stage, @"runtime\python");
        string args = "-I -B -S -X utf8 rune_unpack.py \"" + exe + "\" " +
            payload.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + id;
        var start = new ProcessStartInfo(Path.Combine(root, "python.exe"), args);
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.WorkingDirectory = root;
        start.RedirectStandardError = true;
        // No third-party runtime or developer PATH is needed for the decoder.
        start.EnvironmentVariables["PATH"] = Path.Combine(root, "DLLs") + ";" + Environment.SystemDirectory;
        using (var worker = Process.Start(start)) {
            string error = worker.StandardError.ReadToEnd();
            worker.WaitForExit();
            if (worker.ExitCode == 112) throw new IOException("磁盘空间不足", unchecked((int)0x80070070));
            if (worker.ExitCode != 0) {
                Program.Log("bundle extraction: " + error);
                throw new IOException("无法解压内置运行资源。");
            }
        }
    }

    static void DiscardStage(string stage) {
        try { Directory.Delete(stage, true); }
        catch (DirectoryNotFoundException) { }
        catch (IOException error) { Program.Log("bundle staging cleanup: " + error); }
        catch (UnauthorizedAccessException error) { Program.Log("bundle staging cleanup: " + error); }
    }

    static string Describe(Exception error) {
        string reason;
        switch (error.HResult & 0xffff) {
            case 5: reason = "资源目录无法写入"; break;
            case 32:
            case 33: reason = "资源文件被其他程序占用"; break;
            case 39:
            case 112: reason = "资源目录所在磁盘空间不足"; break;
            case 206: reason = "资源目录路径过长"; break;
            default: reason = error.Message; break;
        }
        return reason + "（0x" + error.HResult.ToString("X8") + "）";
    }
}
