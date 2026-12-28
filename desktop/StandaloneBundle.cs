using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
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
            RequiredSizes(assembly, payload);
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
            FileChecks sizes = null;
            var failures = new List<Exception>();
            var notes = new List<string>();
            foreach (string parent in parents) {
                string stage = null;
                try {
                    string home = Path.GetFullPath(parent);
                    string final = Path.Combine(home, "r6-" + id.Substring(0, 20));
                    if (IsComplete(final, id, assembly, payload, ref sizes)) return final;
                    if (!verified) { VerifyPayload(payload, id); verified = true; }
                    if (sizes == null) sizes = RequiredSizes(assembly, payload);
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
                    if (IsComplete(final, id, assembly, payload, ref sizes)) return final;
                    if (Directory.Exists(final)) {
                        Directory.Move(final, Path.Combine(home, ".old-" + ShortId()));
                    }
                    Directory.Move(stage, final);
                    stage = null;
                    return final;
                } catch (InvalidDataException) { throw; }
                  catch (Exception error) {
                    // Switching directories cannot resolve a security decision or a pinned cache.
                    if (IsBlocked(error) || IsLocked(error)) throw;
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

    internal static int FileCode(Exception ex) {
        var native=ex as System.ComponentModel.Win32Exception;
        if(native!=null)return native.NativeErrorCode;
        return (ex.HResult & 0xffff0000L)==0x80070000L ? ex.HResult & 65535 : 0;
    }
    internal static bool IsBlocked(Exception error) {
        for (var e=error; e!=null; e=e.InnerException) {
            int code=FileCode(e);
            if(code==225 || code==226)return true;
        }
        return false;
    }
    static bool IsLocked(Exception error) {
        int code=FileCode(error);
        return code==32 || code==33;
    }
    static T ReadWithRetry<T>(Func<T> read) {
        for(int attempt=0;;attempt++) {
            try { return read(); }
            catch(IOException ex) {
                if(attempt>=3 || !IsLocked(ex) || IsBlocked(ex))throw;
                System.Threading.Thread.Sleep(60 << attempt);
            }
        }
    }
    static void CheckFileError(int code) {
        if(code==225 || code==226 || code==32 || code==33)
            throw new IOException(code>=225?"系统安全防护阻止了运行文件。":"运行文件正被占用。",unchecked((int)0x80070000)|code);
    }
    static bool HasMarker(string folder, string id) {
        string marker = Path.Combine(folder, ".complete");
        try { return ReadWithRetry(delegate {
            uint flags=GetFileAttributesW(marker);
            if(flags==0xffffffff) {
                int code=Marshal.GetLastWin32Error();
                if (code==2 || code==3) return false;
                throw new IOException("无法读取完成标记。",unchecked((int)0x80070000)|code);
            }
            if((flags & 0x410)!=0)return false;
            using(var file=new FileStream(marker,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new StreamReader(file,Encoding.UTF8,true))
                return file.Length<=512 && reader.ReadToEnd().Trim()==id;
        }); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    // The installed manifest is part of the cache, not a source of expected hashes.
    sealed class FileChecks {
        internal readonly Dictionary<string, long> Sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, string> Hashes = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    static bool AppScript(string name) {
        if (name.StartsWith("runtime/", StringComparison.Ordinal)) {
            switch (Path.GetExtension(name).ToLowerInvariant()) {
                case ".exe": case ".dll": case ".pyd": case ".zip":
                case ".py": case ".pth": case "._pth": return true;
            }
            return false;
        }
        return name.StartsWith("mvp/", StringComparison.Ordinal) &&
            (name.EndsWith(".py", StringComparison.Ordinal) || name.EndsWith(".js", StringComparison.Ordinal) ||
             name.EndsWith(".ps1", StringComparison.Ordinal) || name.EndsWith(".manifest", StringComparison.Ordinal) ||
             name.EndsWith(".json", StringComparison.Ordinal));
    }

    static void ReadAppHashes(Assembly assembly, HashSet<string> names, FileChecks checks) {
        using (var source = assembly.GetManifestResourceStream("Rune.app.sha256")) {
            if (source == null) throw BadPayload("缺少程序校验清单");
            try {
                using (var reader = new StreamReader(source, new UTF8Encoding(false, true), false)) {
                    string line;
                    while ((line = reader.ReadLine()) != null) {
                        if (line.Length < 67 || line[64] != ' ' || line[65] != ' ')
                            throw BadPayload("应用校验清单格式有误");
                        string hash = line.Substring(0, 64), name = line.Substring(66);
                        // Only canonical names from this ZIP may be removed, exactly once.
                        if (hash.Trim("0123456789abcdef".ToCharArray()).Length != 0 || !names.Remove(name))
                            throw BadPayload("应用校验清单条目无效或重复");
                        checks.Hashes.Add(name.Replace('/', '\\'), hash);
                    }
                }
            } catch (DecoderFallbackException) { throw BadPayload("应用校验清单编码有误"); }
            if (names.Count != 0) throw BadPayload("应用校验清单不完整");
        }
    }

    static FileChecks RequiredSizes(Assembly assembly, Stream payload) {
        var checks = new FileChecks();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var invalid = Path.GetInvalidFileNameChars();
        payload.Position = 0;
        using (var archive = new ZipArchive(payload, ZipArchiveMode.Read, true)) {
            foreach (var entry in archive.Entries) {
                string name = entry.FullName;
                if (!AppScript(name)) continue;
                foreach (string part in name.Split('/')) {
                    if (part.Length == 0 || part.IndexOfAny(invalid) >= 0 || part.EndsWith(".", StringComparison.Ordinal)
                        || part.EndsWith(" ", StringComparison.Ordinal)) throw BadPayload("应用资源路径无效");
                }
                string file = name.Replace('/', '\\');
                if (!names.Add(name) || checks.Sizes.ContainsKey(file)) throw BadPayload("应用资源路径重复");
                checks.Sizes.Add(file, entry.Length);
            }
            foreach (string file in Required) {
                var entry = archive.GetEntry(file.Replace('\\', '/'));
                if (entry == null || entry.Length <= 0) throw BadPayload("缺少有效的 " + file);
                checks.Sizes[file] = entry.Length;
            }
        }
        ReadAppHashes(assembly, names, checks);
        return checks;
    }

    // Validate the packaged interpreters, extensions and scripts on cache hits
    // as well as first launch. Use a single read handle, including long paths.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string file,uint access,uint share,IntPtr security,
        uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFileAttributesW(string path);
    static bool RegularDirectory(string path) {
        uint flags=GetFileAttributesW(path);
        if(flags==0xffffffff)CheckFileError(Marshal.GetLastWin32Error());
        return flags!=0xffffffff && (flags & 0x410)==0x10;
    }
    static string FileIssue(string folder, FileChecks checks) {
        string full=Path.GetFullPath(folder);
        if (full.StartsWith(@"\\",StringComparison.Ordinal)) return "运行资源必须位于本机";
        string prefix=@"\\?\"+full.TrimEnd('\\')+@"\";
        if (!RegularDirectory(prefix.TrimEnd('\\'))) return "运行目录不可用";
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var hash = new SHA256Cng()) {
            foreach (var item in checks.Sizes) {
                string path=prefix+item.Key;
                for (int i=item.Key.IndexOf('\\');i>=0;i=item.Key.IndexOf('\\',i+1)) {
                    string parent=prefix+item.Key.Substring(0,i);
                    if (seen.Add(parent) && !RegularDirectory(parent)) return "找不到有效的资源目录，无法读取 "+item.Key;
                }
                uint attr=GetFileAttributesW(path);
                if(attr==0xffffffff)CheckFileError(Marshal.GetLastWin32Error());
                if (attr==0xffffffff || (attr & 0x410)!=0) return "找不到有效文件 "+item.Key;
                using (var handle=ReadWithRetry(delegate {
                    var h=CreateFileW(path,0x80000000,1,IntPtr.Zero,3,0x08200000,IntPtr.Zero);
                    if(h.IsInvalid) {
                        int code=Marshal.GetLastWin32Error();
                        try { CheckFileError(code); }
                        catch { h.Dispose(); throw; }
                    }
                    return h;
                })) {
                    if (handle.IsInvalid) return "资源无法读取 "+item.Key;
                    using (var file=new FileStream(handle,FileAccess.Read,65536)) {
                        if (file.Length!=item.Value) return item.Key+" 大小异常";
                        string expected;
                        if (checks.Hashes.TryGetValue(item.Key,out expected)) {
                            string actual=BitConverter.ToString(hash.ComputeHash(file)).Replace("-","");
                            if (!String.Equals(expected,actual,StringComparison.OrdinalIgnoreCase))
                                return item.Key+" 内容异常";
                        }
                    }
                }
            }
        }
        return null;
    }

    static bool IsComplete(string folder, string id, Assembly assembly, Stream payload, ref FileChecks sizes) {
        if (!HasMarker(folder, id)) return false;
        if (sizes == null) sizes = RequiredSizes(assembly, payload);
        string issue = FileIssue(folder, sizes);
        if (issue == null) return true;
        Program.Log("bundle cache repair: " + issue);
        return false;
    }

    static void CheckExtracted(string folder, FileChecks sizes) {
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

    const int DecoderTimeoutMs = 90000;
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
            // Drain in bounded memory. A stuck decoder must not pin the launch indefinitely.
            var drain=worker.StandardError.BaseStream.CopyToAsync(Stream.Null);
            drain.ContinueWith(fault=>{ var observed=fault.Exception; },
                System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
            if(!worker.WaitForExit(DecoderTimeoutMs)) {
                try { if(!worker.HasExited)worker.Kill(); }
                catch(InvalidOperationException) {}
                catch(System.ComponentModel.Win32Exception ex) { Program.Log("decoder stop: "+ex.NativeErrorCode); }
                worker.WaitForExit(2000);
                throw new TimeoutException("运行资源准备超时，请稍后重新打开。");
            }
            if(worker.ExitCode==225 || worker.ExitCode==226)CheckFileError(worker.ExitCode);
            if (worker.ExitCode == 112) throw new IOException("磁盘空间不足", unchecked((int)0x80070070));
            if (worker.ExitCode != 0) {
                Program.Log("bundle extraction: exit " + worker.ExitCode);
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
