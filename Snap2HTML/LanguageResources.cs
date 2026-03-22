using System;
using System.Collections.Generic;
using System.IO;

namespace Snap2HTML
{
    internal sealed class LanguageResources
    {
        private readonly Dictionary<string, string> values;

        private LanguageResources(Dictionary<string, string> values)
        {
            this.values = values;
        }

        public static LanguageResources Load(string filePath)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (File.Exists(filePath))
            {
                foreach (var rawLine in File.ReadAllLines(filePath))
                {
                    var line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var index = line.IndexOf('=');
                    if (index <= 0)
                    {
                        continue;
                    }

                    var key = line.Substring(0, index).Trim();
                    var value = line.Substring(index + 1).Trim();
                    if (key.Length == 0)
                    {
                        continue;
                    }

                    values[key] = value;
                }
            }

            return new LanguageResources(values);
        }

        public string Get(string key, string fallback)
        {
            if (values.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value))
            {
                return value;
            }

            return fallback;
        }
    }
}
