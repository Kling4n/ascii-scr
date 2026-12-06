// Writes a PNG without any library: 8-bit RGB, each row filtered with Up or none,
// whichever is smaller, and compressed with the framework's Deflate.
using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace AsciiSS
{
    public static class Png
    {
        /// <summary>Pixels 0xAARRGGBB, rows from the top.</summary>
        public static void Save(int[] pixels, int w, int h, string path)
        {
            using (var f = File.Create(path)) Write(f, pixels, w, h);
        }

        public static void Write(Stream output, int[] pixels, int w, int h)
        {
            output.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            var ihdr = new byte[13];
            Big(ihdr, 0, (uint)w);
            Big(ihdr, 4, (uint)h);
            ihdr[8] = 8;   // bits per channel
            ihdr[9] = 2;   // RGB
            Chunk(output, "IHDR", ihdr, ihdr.Length);

            int stride = w * 3;
            var raw = new byte[(stride + 1) * h];
            var prev = new byte[stride];
            var row = new byte[stride];
            uint a = 1, b = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int p = pixels[y * w + x];
                    row[x * 3] = (byte)(p >> 16);
                    row[x * 3 + 1] = (byte)(p >> 8);
                    row[x * 3 + 2] = (byte)p;
                }
                // Up when it gives more zeros, which deflate likes
                int same = 0;
                if (y > 0) for (int i = 0; i < stride; i++) if (row[i] == prev[i]) same++;
                bool up = y > 0 && same * 2 > stride;
                int o = y * (stride + 1);
                raw[o] = (byte)(up ? 2 : 0);
                for (int i = 0; i < stride; i++) raw[o + 1 + i] = up ? (byte)(row[i] - prev[i]) : row[i];
                var t = prev;
                prev = row;
                row = t;
            }
            // zlib: a header, the deflate stream and the Adler-32 of the raw bytes
            for (int i = 0; i < raw.Length; i++)
            {
                a = (a + raw[i]) % 65521;
                b = (b + a) % 65521;
            }
            byte[] packed;
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(0x78);
                ms.WriteByte(0x9C);
                using (var d = new DeflateStream(ms, CompressionLevel.Optimal, true)) d.Write(raw, 0, raw.Length);
                var adler = new byte[4];
                Big(adler, 0, (b << 16) | a);
                ms.Write(adler, 0, 4);
                packed = ms.ToArray();
            }
            Chunk(output, "IDAT", packed, packed.Length);
            Chunk(output, "IEND", new byte[0], 0);
        }

        static void Big(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v >> 24);
            b[o + 1] = (byte)(v >> 16);
            b[o + 2] = (byte)(v >> 8);
            b[o + 3] = (byte)v;
        }

        static uint[] crcTable;

        static void Chunk(Stream s, string type, byte[] data, int length)
        {
            if (crcTable == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    t[n] = c;
                }
                crcTable = t;
            }
            var head = new byte[8];
            Big(head, 0, (uint)length);
            Encoding.ASCII.GetBytes(type, 0, 4, head, 4);
            s.Write(head, 0, 8);
            s.Write(data, 0, length);
            uint crc = 0xFFFFFFFFu;
            for (int i = 4; i < 8; i++) crc = crcTable[(crc ^ head[i]) & 0xFF] ^ (crc >> 8);
            for (int i = 0; i < length; i++) crc = crcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            var tail = new byte[4];
            Big(tail, 0, crc ^ 0xFFFFFFFFu);
            s.Write(tail, 0, 4);
        }
    }
}
