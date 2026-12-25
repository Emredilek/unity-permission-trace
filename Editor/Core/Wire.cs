using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Emredilek.PermissionTrace
{
    // Bounded, read-only decoder for the few AAPT2 / bundletool protobuf fields in use.
    internal sealed class Wire
    {
        readonly byte[] bytes;
        readonly int first, end;
        public readonly int number, kind;
        public readonly ulong integer;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        Wire(byte[] data, int offset, int size, int number = 0, int kind = 2, ulong integer = 0)
        {
            bytes = data;
            first = offset;
            end = checked(offset + size);
            this.number = number;
            this.kind = kind;
            this.integer = integer;
        }

        public static Wire Read(ZipArchiveEntry entry)
        {
            if (entry == null || entry.Length < 1 || entry.Length > 16 * 1024 * 1024)
                throw new InvalidDataException("Missing or oversized bundle metadata.");
            byte[] data = new byte[(int)entry.Length];
            using (var stream = entry.Open())
            {
                int n = 0;
                while (n < data.Length)
                {
                    int read = stream.Read(data, n, data.Length - n);
                    if (read <= 0) throw new EndOfStreamException("Truncated bundle metadata.");
                    n += read;
                }
            }
            return new Wire(data, 0, data.Length);
        }

        ulong ReadVar(ref int pos)
        {
            ulong result = 0;
            for (int shift = 0; shift < 64 && pos < end; shift += 7)
            {
                byte b = bytes[pos++];
                if (shift == 63 && b > 1) break;
                result |= (ulong)(b & 127) << shift;
                if (b < 128) return result;
            }
            throw new InvalidDataException("Invalid protobuf integer.");
        }

        public IEnumerable<Wire> Fields(int match = 0)
        {
            if (kind != 2) throw new InvalidDataException("Expected a length-delimited message.");
            int pos = first;
            int count = 0;
            while (pos < end)
            {
                if (++count > 200000) throw new InvalidDataException("Metadata field limit exceeded.");
                ulong tag = ReadVar(ref pos);
                int id = checked((int)(tag >> 3)), type = (int)(tag & 7);
                if (id <= 0) throw new InvalidDataException("Invalid protobuf tag.");
                ulong num = 0;
                int length;
                switch (type)
                {
                    case 0: num = ReadVar(ref pos); length = 0; break;
                    case 1: length = 8; break;
                    case 2: length = checked((int)ReadVar(ref pos)); break;
                    case 5: length = 4; break;
                    default: throw new InvalidDataException("Unsupported wire type.");
                }
                if (length > end - pos) throw new InvalidDataException("Truncated message.");
                if (match == 0 || id == match) yield return new Wire(bytes, pos, length, id, type, num);
                pos += length;
            }
        }

        public Wire Get(int id) => Fields(id).LastOrDefault();

        public string String(int id)
        {
            Wire field = Get(id);
            if (field == null) return "";
            if (field.kind != 2) throw new InvalidDataException("Invalid text field.");
            return Utf8.GetString(bytes, field.first, field.end - field.first);
        }
    }
}
