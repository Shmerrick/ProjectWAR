using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace LosBuilder.Generation
{
    internal sealed class AssetIndex
    {
        private readonly Dictionary<string, string> _lookup = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _ambiguous = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);

        public static AssetIndex Build(string assetDbRoot, System.Action<string> info)
        {
            var index = new AssetIndex();
            int count = 0;

            foreach (string filePath in Directory.EnumerateFiles(assetDbRoot, "*.nif", SearchOption.AllDirectories))
            {
                count++;
                index.AddPath(filePath);
            }

            info("Indexed " + count + " NIF assets from " + assetDbRoot);
            return index;
        }

        public bool TryResolve(string sourceName, string collisionName, out string resolvedPath)
        {
            resolvedPath = null;

            foreach (string candidate in BuildCandidates(collisionName))
            {
                if (TryResolveInternal(candidate, out resolvedPath))
                    return true;
            }

            foreach (string candidate in BuildCandidates(sourceName))
            {
                if (TryResolveInternal(candidate, out resolvedPath))
                    return true;
            }

            return false;
        }

        public static string NormalizeLookupKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            return value.Trim().Replace('\\', '/').ToLowerInvariant();
        }

        private void AddPath(string fullPath)
        {
            foreach (string key in BuildCandidates(fullPath))
            {
                if (key == null)
                    continue;
                string existing;
                if (_lookup.TryGetValue(key, out existing))
                {
                    if (!existing.Equals(fullPath, System.StringComparison.OrdinalIgnoreCase) && !IdenticalFiles(existing, fullPath))
                        _ambiguous[key] = existing + " and " + fullPath;
                    continue;
                }
                _lookup[key] = fullPath;
            }
        }

        private bool TryResolveInternal(string candidate, out string resolvedPath)
        {
            resolvedPath = null;
            if (string.IsNullOrWhiteSpace(candidate))
                return false;

            string normalized = NormalizeLookupKey(candidate);
            string ambiguity;
            if (normalized != null && _ambiguous.TryGetValue(normalized, out ambiguity))
                throw new InvalidDataException("Ambiguous NIF asset name '" + candidate + "': " + ambiguity);
            return normalized != null && _lookup.TryGetValue(normalized, out resolvedPath);
        }

        private static bool IdenticalFiles(string left, string right)
        {
            if (new FileInfo(left).Length != new FileInfo(right).Length)
                return false;
            using (SHA256 hash = SHA256.Create())
            using (FileStream leftStream = File.OpenRead(left))
            using (FileStream rightStream = File.OpenRead(right))
                return hash.ComputeHash(leftStream).SequenceEqual(hash.ComputeHash(rightStream));
        }

        private static IEnumerable<string> BuildCandidates(string value)
        {
            string normalized = NormalizeLookupKey(value);
            if (normalized == null)
                yield break;

            yield return normalized;

            string fileName = Path.GetFileName(normalized);
            if (!string.IsNullOrWhiteSpace(fileName) && !fileName.Equals(normalized, System.StringComparison.OrdinalIgnoreCase))
                yield return fileName;

            string stripped = StripAssetPrefix(fileName);
            if (!string.IsNullOrWhiteSpace(stripped) && !stripped.Equals(fileName, System.StringComparison.OrdinalIgnoreCase))
                yield return stripped;

            // Only register names actually supplied by this asset. Inventing a
            // _collision alias here let a visual mesh shadow a real collision file.
        }

        private static string StripAssetPrefix(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return fileName;

            return Regex.Replace(fileName, @"^[a-z]{2}\.\d+\.\d+\.", string.Empty, RegexOptions.IgnoreCase);
        }
    }
}
