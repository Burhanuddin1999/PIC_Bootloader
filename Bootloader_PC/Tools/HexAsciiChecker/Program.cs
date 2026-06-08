using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HexAsciiChecker
{
    // Simple console tool to load Intel HEX file, extract data bytes, and report missing ASCII characters.
    // Usage: HexAsciiChecker.exe <path-to-hex-file>
    internal static class Program
    {
        private static void Main(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("Usage: HexAsciiChecker.exe <path-to-hex-file>");
                return;
            }

            var path = args[0];
            if (!File.Exists(path))
            {
                Console.WriteLine($"File not found: {path}");
                return;
            }

            var lines = File.ReadAllLines(path);
            var dataBytes = ExtractDataBytes(lines);

            // ASCII range 0x20 (space) to 0x7E (~) inclusive
            var present = new bool[0x7F];
            foreach (var b in dataBytes)
            {
                if (b < present.Length) present[b] = true;
            }

            var missing = new List<char>();
            for (int c = 0x20; c <= 0x7E; c++)
            {
                if (!present[c]) missing.Add((char)c);
            }

            Console.WriteLine($"Total data bytes: {dataBytes.Count}");
            Console.WriteLine($"Missing ASCII characters (0x20-0x7E): {missing.Count}");
            if (missing.Count > 0)
            {
                Console.WriteLine("Missing chars:");
                for (int i = 0; i < missing.Count; i++)
                {
                    Console.WriteLine($"0x{(int)missing[i]:X2} - '{missing[i]}'");
                }
            }
            else
            {
                Console.WriteLine("All ASCII printable characters present.");
            }
        }

        private static List<byte> ExtractDataBytes(string[] lines)
        {
            var result = new List<byte>();
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (!line.StartsWith(":")) continue;
                var hex = line.Substring(1).Trim();
                if (hex.Length < 10) continue;
                try
                {
                    int byteCount = Convert.ToInt32(hex.Substring(0, 2), 16);
                    int recordType = Convert.ToInt32(hex.Substring(6, 2), 16);
                    if (recordType != 0) continue; // only data records
                    for (int i = 0; i < byteCount; i++)
                    {
                        var b = Convert.ToByte(hex.Substring(8 + i * 2, 2), 16);
                        result.Add(b);
                    }
                }
                catch
                {
                    // ignore parse errors in this simple tool
                }
            }

            return result;
        }
    }
}
