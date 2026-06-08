using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bootloader_PC
{
    /// <summary>
    /// Intel HEX parser and streamer for PIC16F877A bootloader.
    /// Parses HEX records, detects gaps, and fills them with 0xFFFF filler words.
    /// </summary>
    public class HexParser
    {
        private const ushort FillerWord = 0xFFFF;
     

    /// <summary>
    /// Represents a parsed HEX record with address, type, and data.
    /// </summary>
    private class HexRecord
        {
            public ushort Address { get; set; }
            public byte Type { get; set; }
            public byte[] Data { get; set; } = Array.Empty<byte>();
        }

        /// <summary>
        /// Parses Intel HEX file and returns a stream of 16-bit words with gaps filled.
        /// </summary>
        /// <param name="hexLines">Array of HEX file lines</param>
        /// <param name="errorCallback">Optional callback for logging parsing errors</param>
        /// <returns>List of 16-bit words to transmit (including filler 0xFFFF for gaps)</returns>
        public static List<ushort> ParseAndStreamWithGapFilling(string[] hexLines, Action<string>? errorCallback = null)
        {
            var records = ParseHexRecords(hexLines, errorCallback);
            var stream = ApplyGapFilling(records, errorCallback);
            return stream;
        }

        /// <summary>
        /// Parses Intel HEX records from lines.
        /// Format: :LLAAAATTDD...CC
        /// </summary>
        private static List<HexRecord> ParseHexRecords(string[] hexLines, Action<string>? errorCallback)
        {
            var records = new List<HexRecord>();

            // Skip the last 3 lines (EOF and metadata records typically)
            int linesToParse = Math.Max(0, hexLines.Length - 2);

            for (int lineIdx = 0; lineIdx < linesToParse; lineIdx++)
            {
                var line = hexLines[lineIdx];
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                try
                {
                    if (!line.StartsWith(":"))
                        continue;

                    var hexStr = line.Substring(1).Trim();
                    if (hexStr.Length < 10)
                    {
                        errorCallback?.Invoke($"Line too short: {line}");
                        continue;
                    }

                    // Parse header
                    int byteCount = Convert.ToInt32(hexStr.Substring(0, 2), 16);
                    ushort address = Convert.ToUInt16(hexStr.Substring(2, 4), 16);
                    byte recordType = Convert.ToByte(hexStr.Substring(6, 2), 16);

                    // Extract data
                    byte[] data = new byte[byteCount];
                    for (int i = 0; i < byteCount; i++)
                    {
                        data[i] = Convert.ToByte(hexStr.Substring(8 + i * 2, 2), 16);
                    }

                    records.Add(new HexRecord
                    {
                        Address = address,
                        Type = recordType,
                        Data = data
                    });
                }
                catch (Exception ex)
                {
                    errorCallback?.Invoke($"Failed to parse line '{line}': {ex.Message}");
                }
            }

            return records;
        }

        /// <summary>
        /// Applies gap filling to create a continuous stream of 16-bit words.
        /// </summary>
        private static List<ushort> ApplyGapFilling(List<HexRecord> records, Action<string>? errorCallback)
        {
            var wordStream = new List<ushort>();
            byte trigger = (byte)';';
            // Filter to data records only (type 00), sort by address
            var dataRecords = records
                .Where(r => r.Type == 0x00)
                .OrderBy(r => r.Address)
                .ToList();
            if (records.Where(r => r.Type == 0x00)
           .SelectMany(r => r.Data)
           .Contains(trigger))
            {
                throw new Exception("Trigger byte ';' found in firmware image.");
            }
            if (dataRecords.Count == 0)
            {
                errorCallback?.Invoke("No data records found in HEX file");
                return wordStream;
            }

            ushort currentAddress = dataRecords[0].Address;
            int totalDataBytes = 0;
            int totalFillerWords = 0;

            foreach (var record in dataRecords)
            {
                // Check for gap: if next record address > current end address
                if (record.Address > currentAddress)
                {
                    ushort gapStart = currentAddress;
                    ushort gapEnd = record.Address;
                    ushort gapBytes = (ushort)(gapEnd - gapStart);
                    // Calculate words: gap byte size divided by 2, rounded up only if odd
                    ushort gapWords = (ushort)((gapBytes + 1) / 2);

                    errorCallback?.Invoke($"Gap detected at byte address 0x{gapStart:X4}-0x{gapEnd:X4}: {gapBytes} bytes ({gapWords} words). Filling with 0xFFFF.");

                    // Fill gap with 0xFFFF words
                    for (int i = 0; i < gapWords; i++)
                    {
                        wordStream.Add(FillerWord);
                    }
                    totalFillerWords += gapWords;

                    currentAddress = record.Address;
                }

                // Convert data bytes to 16-bit words (little-endian pairing)
                // PIC16F877A expects: low byte first, high byte second
                errorCallback?.Invoke($"Record at address 0x{record.Address:X4}: {record.Data.Length} bytes");

                for (int i = 0; i < record.Data.Length; i += 2)
                {
                    ushort word;
                    if (i + 1 < record.Data.Length)
                    {
                        // Two bytes available: low byte first, high byte second
                        word = (ushort)(record.Data[i] | (record.Data[i + 1] << 8));
                    }
                    else
                    {
                        // Odd byte: pair with 0xFF (high byte)
                        word = (ushort)(record.Data[i] | 0xFF00);
                    }
                    wordStream.Add(word);
                }

                totalDataBytes += record.Data.Length;

                // Update current address: each data byte increments the address by 1
                currentAddress = (ushort)(record.Address + record.Data.Length);
            }

            int totalWords = wordStream.Count;
            int totalBytes = totalWords * 2;
            errorCallback?.Invoke($"Parsing complete: {dataRecords.Count} data records, {totalDataBytes} real data bytes, {totalFillerWords} filler words");
            errorCallback?.Invoke($"Final stream: {totalWords} words = {totalBytes} bytes (real: {totalDataBytes}, filler: {totalFillerWords * 2})");

            return wordStream;
        }
    }
}
