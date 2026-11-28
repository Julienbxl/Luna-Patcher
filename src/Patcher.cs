using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LunaPatcher
{
    internal static class Patcher
    {
        private const string Codec = "Lcom/amazon/spiderpork/streamconfig/codec/CodecConfig;";
        private const string Anchor = "invoke-direct/range {v0 .. v6}, " + Codec +
            "-><init>(Ljava/lang/String;Ljava/lang/String;Ljava/lang/Integer;Ljava/lang/Integer;ZZ)V";
        private const string Query = "invoke-virtual {v0}, " + Codec + "->isLowLatency()Z";
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        internal static void Run(string input, string output, bool adaptSize, bool replace, Action<string> status)
        {
            input = Path.GetFullPath(input);
            output = Path.GetFullPath(output);
            if (!File.Exists(input)) throw new FileNotFoundException("Could not find the source APK." + Environment.NewLine + input, input);
            if (!String.Equals(Path.GetExtension(output), ".apk", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose an output filename with the .apk extension.");
            if (String.Equals(input, output, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a different output path to keep the original APK.");
            if (!replace && File.Exists(output)) throw new IOException("The output file already exists." + Environment.NewLine + output);
            string parent = Path.GetDirectoryName(output);
            if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Could not find the output folder." + Environment.NewLine + parent);

            string app = AppDomain.CurrentDomain.BaseDirectory;
            string java = Path.Combine(app, "runtime", "bin", "java.exe");
            string apktool = Path.Combine(app, "tools", "apktool.jar");
            string signer = Path.Combine(app, "tools", "signer.jar");
            foreach (string path in new[] { java, apktool, signer })
                if (!File.Exists(path)) throw new FileNotFoundException("Extract the full Windows ZIP. A required file is missing." + Environment.NewLine + path, path);

            string work = Path.Combine(Path.GetTempPath(), "luna-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            Directory.CreateDirectory(work);
            string staged = Path.Combine(parent, ".luna-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                status("Reading the selected APK…");
                string source = Path.Combine(work, "source.apk");
                File.Copy(input, source);
                string[] abis = Inspect(source, adaptSize, false);
                string project = Path.Combine(work, "decoded");
                string framework = Path.Combine(work, "framework");
                status("Decoding the app and its Android resources…");
                // Keep the resource table and its file names in sync. A raw-resource
                // round trip on NTFS loses entries such as res/vZ.xml and res/vz.xml.
                Java(work, java, apktool, "Decoding", "d", "-p", framework, "-o", project, source);
                status("Applying the low-latency codec filter…");
                FixCodecSelection(project);
                foreach (string abi in abis)
                {
                    status("Patching the decoder resolution (" + abi + ")…");
                    DecoderPatch.Targets[abi].Apply(Path.Combine(project, "lib", abi, "libDCVClient.so"));
                }
                string rebuilt = Path.Combine(work, "rebuilt.apk");
                status("Rebuilding the APK…");
                Java(work, java, apktool, "Rebuilding", "b", "-p", framework, "-o", rebuilt, project);
                Inspect(rebuilt, adaptSize, true);

                status("Aligning, signing and verifying the APK…");
                string signedDir = Directory.CreateDirectory(Path.Combine(work, "signed")).FullName;
                Java(work, java, signer, "Signing", "--apks", rebuilt, "--out", signedDir);
                string[] signed = Directory.GetFiles(signedDir, "*.apk");
                if (signed.Length != 1) throw new IOException("Expected the signer to produce exactly one APK.");
                Java(work, java, signer, "Signature verification", "--apks", signed[0], "--onlyVerify");
                File.Copy(signed[0], staged);
                if (replace && File.Exists(output)) File.Replace(staged, output, null);
                else File.Move(staged, output);
            }
            finally
            {
                try { if (File.Exists(staged)) File.Delete(staged); }
                finally
                {
                    try { Directory.Delete(work, true); }
                    catch (IOException) { status("Temporary files remain in " + work); }
                    catch (UnauthorizedAccessException) { status("Temporary files remain in " + work); }
                }
            }
        }

        private static string[] Inspect(string path, bool adaptSize, bool mustBePatched)
        {
            var abis = new List<string>();
            using (var apk = ZipFile.OpenRead(path))
            {
                if (apk.GetEntry("AndroidManifest.xml") == null || apk.GetEntry("classes.dex") == null)
                    throw new InvalidDataException("Select the base Amazon Luna APK for Android TV.");
                if (!adaptSize) return abis.ToArray();
                foreach (var entry in apk.Entries)
                {
                    string[] parts = entry.FullName.Split('/');
                    if (parts.Length != 3 || parts[0] != "lib" || parts[2] != "libDCVClient.so") continue;
                    string abi = parts[1];
                    DecoderPatch patch;
                    if (abis.Contains(abi) || !DecoderPatch.Targets.TryGetValue(abi, out patch))
                        throw new InvalidDataException("Unexpected decoder library entry " + entry.FullName + ". Expected one library per supported ARM architecture.");
                    using (var stream = entry.Open())
                    {
                        string hash = DecoderPatch.Hash(stream);
                        if (hash != patch.PatchedHash && (mustBePatched || hash != patch.OriginalHash))
                            throw new InvalidDataException("Unexpected " + abi + " decoder library (SHA-256 " + hash +
                                "). The resolution fix targets Luna 1.14101.0018.0-release. " +
                                "For the low-latency filter alone, clear the TCL checkbox or use --latency-only.");
                    }
                    abis.Add(abi);
                }
                if (abis.Count == 0) throw new InvalidDataException("This APK is missing the Android TV DCV decoder.");
            }
            return abis.ToArray();
        }

        private static void FixCodecSelection(string project)
        {
            string relative = Path.Combine("com", "amazon", "spiderpork", "streamconfig", "codec", "CodecUtils.smali");
            string[] files = Directory.GetDirectories(project, "smali*").Select(d => Path.Combine(d, relative)).Where(File.Exists).ToArray();
            if (files.Length != 1) throw new InvalidDataException("Expected exactly one Luna video codec class.");
            string[] lines = File.ReadAllLines(files[0], Utf8);
            var matches = Enumerable.Range(0, lines.Length).Where(i => lines[i].Trim() == Anchor).ToArray();
            if (matches.Length != 1) throw new InvalidDataException("This version of Luna uses an unrecognized codec selection pattern.");
            int index = matches[0];
            string method = lines.Take(index).LastOrDefault(s => s.StartsWith(".method ", StringComparison.Ordinal));
            if (method == null || !method.EndsWith(")" + Codec, StringComparison.Ordinal))
                throw new InvalidDataException("The codec selection method has changed in this version of Luna.");

            var next = lines.Skip(index + 1).TakeWhile(s => s.Trim() != ".end method").Select(s => s.Trim())
                .Where(s => s.Length > 0 && s[0] != '.' && s[0] != '#').Take(6).ToArray();
            if (next.Length == 6 && next[0] == Query && next[1] == "move-result v1" &&
                next[2] == "if-nez v1, " + next[5] && next[5].StartsWith(":") &&
                next[3] == "const/4 v1, 0x0" && next[4] == "return-object v1") return;
            // v1 holds an old constructor argument. Only reuse it when the original
            // method overwrites it immediately on the supported-codec path.
            if (next.Length == 0 || !Regex.IsMatch(next[0], @"^const-string(?:/jumbo)? v1, "))
                throw new InvalidDataException("The register layout in this codec method is incompatible with the low-latency filter.");
            const string label = ":luna_low_latency_supported";
            if (lines.Any(s => s.Trim() == label)) throw new InvalidDataException("Found a partially applied low-latency filter.");
            var insert = new[] { "", "    " + Query, "    move-result v1", "    if-nez v1, " + label,
                "    const/4 v1, 0x0", "    return-object v1", "    " + label, "" };
            File.WriteAllLines(files[0], lines.Take(index + 1).Concat(insert).Concat(lines.Skip(index + 1)), Utf8);
        }

        // Windows CreateProcess takes a command line. Escape arguments for the
        // Java launcher and invoke it directly, so file names are never shell code.
        private static string Quote(string arg)
        {
            var s = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\') { slashes++; continue; }
                s.Append('\\', c == '"' ? 2 * slashes + 1 : slashes);
                s.Append(c);
                slashes = 0;
            }
            return s.Append('\\', 2 * slashes).Append('"').ToString();
        }

        private static void Java(string work, string java, string jar, string stage, params string[] args)
        {
            var all = new[] { "-Dfile.encoding=UTF-8", "-Duser.language=en", "-Djava.io.tmpdir=" + work, "-jar", jar }.Concat(args);
            var start = new ProcessStartInfo(java, String.Join(" ", all.Select(Quote))) {
                WorkingDirectory = work, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardOutput = true,
                StandardErrorEncoding = Utf8, StandardOutputEncoding = Utf8
            };
            var tail = new Queue<string>();
            DataReceivedEventHandler collect = delegate(object sender, DataReceivedEventArgs e) {
                if (String.IsNullOrWhiteSpace(e.Data)) return;
                lock (tail) { tail.Enqueue(e.Data); if (tail.Count > 24) tail.Dequeue(); }
            };
            using (var p = new Process { StartInfo = start })
            {
                p.OutputDataReceived += collect;
                p.ErrorDataReceived += collect;
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new IOException(stage + " failed with exit code " + p.ExitCode + "." + Environment.NewLine + String.Join(Environment.NewLine, tail));
            }
        }
    }
}
