using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace LunaPatcher
{
    // VideoPipeline::applyServerChannelConfig in Luna 1.14101.0018.0-release.
    // The first two size arguments to VideoDecoder already hold the negotiated
    // stream size. Use that pair for the initial dimensions as well, falling
    // back to the original display size if either negotiated dimension is zero.
    // The allocation, constructor call, format keys and low-latency flag are preserved.
    internal sealed class DecoderPatch
    {
        internal readonly string OriginalHash, PatchedHash;
        internal readonly int Offset;
        private readonly byte[] before, after;

        private DecoderPatch(string original, string patched, int offset, string oldCode, string newCode)
        {
            OriginalHash = original;
            PatchedHash = patched;
            Offset = offset;
            before = Hex(oldCode);
            after = Hex(newCode);
            if (before.Length != after.Length) throw new InvalidOperationException("Invalid patch length.");
        }

        internal static readonly Dictionary<string, DecoderPatch> Targets = new Dictionary<string, DecoderPatch> {
            // Thumb-2: r4 = pipeline, r5 = negotiated size. [sp] gets the maximum
            // dimensions, [sp+8] the initial dimensions. Pick [r5] when both
            // words are nonzero, else [r4+0x18]. Restore the original surface,
            // clock and codec-name arguments before the original constructor call.
            { "armeabi-v7a", new DecoderPatch(
                "2ec7240cc2d99c7b87791d165859909c6f878b3508044d87270ebe493b0c5fe9",
                "1a743164fa59de4c333905243d46c8827915ee2e8916b3c15c06011aa31a0f37", 0x90902,
                "04f54031 8046 01f5c24e e168 d4e9060a d5e9009c d4e90a23 04f54034 cde9020a 4046 04f5c144 cde9009c cde9044e",
                "8046 d5e90023 cde90023 02b1 0bb9 d4e90623 cde90223 a5f58071 a5f18002 cde90412 e168 d4e90a23 00bf 00bf 00bf") },
            // AArch64: load the validated stream size into w3/w4 from
            // [x22+0x80]. Initially w5/w6 contain the display size [x19+0x50].
            // Two CBZ instructions keep that fallback if either word is zero.
            // Otherwise reload the negotiated pair into w5/w6 as well.
            { "arm64-v8a", new DecoderPatch(
                "4a9309074c4bffade37223b2ed419d00ba88471b407fdc698586f925b0b0901a",
                "4058e880ce6baccb87054782c09f8914a673463ea3b59b3e7231449fc3211d92", 0xc489c,
                "68e24091 00058052 16410791 ee370294 610e40f9 623240f9 f40300aa 651a4a29 a35242b9 a45642b9 68e24091 f60300f9 07410591",
                "b6420791 00058052 f60300f9 ee370294 610e40f9 623240f9 f40300aa c3125029 651a4a29 63000034 44000034 c51a5029 a7420591") }
        };

        private static byte[] Hex(string text)
        {
            string digits = text.Replace(" ", "");
            var bytes = new byte[digits.Length / 2];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = Convert.ToByte(digits.Substring(i * 2, 2), 16);
            return bytes;
        }

        internal static string Hash(Stream stream)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        internal void Apply(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            string hash = Hash(new MemoryStream(data));
            if (hash == PatchedHash) return;
            if (hash != OriginalHash || !data.Skip(Offset).Take(before.Length).SequenceEqual(before))
                throw new InvalidDataException("Unexpected decoder library." + Environment.NewLine + path);
            Buffer.BlockCopy(after, 0, data, Offset, after.Length);
            if (Hash(new MemoryStream(data)) != PatchedHash)
                throw new InvalidDataException("The patched decoder library failed verification.");
            File.WriteAllBytes(path, data);
        }
    }
}
