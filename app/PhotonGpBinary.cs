#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace UnrailedAndroidHost
{
    internal static class PhotonGpBinary
    {
        public sealed class IncomingMessage
        {
            public bool IsPing { get; init; }
            public int PingServerTime { get; init; }
            public int PingClientTime { get; init; }
            public byte MsgType { get; init; }
            public byte Code { get; init; }
            public short ReturnCode { get; init; }
            public string? DebugMessage { get; init; }
            public Dictionary<byte, object?> Parameters { get; } = new();
        }

        public static byte[] BuildInitRequest(string appId)
        {
            // V1.6 TCP Init (41 bytes): 0xF3 0x00 0x01 0x06 0x00 0x04 0x01 0x06 0x00 + 32-byte appId
            byte[] payload = new byte[41];
            payload[0] = 0xF3;
            payload[1] = 0x00;
            payload[2] = 0x01;
            payload[3] = 0x06;
            payload[4] = 0x00;
            payload[5] = 0x04;
            payload[6] = 0x01;
            payload[7] = 0x06;
            payload[8] = 0x00;
            byte[] ab = Encoding.ASCII.GetBytes(appId ?? string.Empty);
            Buffer.BlockCopy(ab, 0, payload, 9, Math.Min(32, ab.Length));
            return payload;
        }

        public static byte[] BuildOperationRequest(byte opCode, Dictionary<byte, object?> parameters)
        {
            using var ms = new MemoryStream(128);
            ms.WriteByte(0xF3);
            ms.WriteByte(0x02); // OperationRequest
            ms.WriteByte(opCode);
            WriteInt16BE(ms, (short)parameters.Count);
            foreach (var kv in parameters)
            {
                ms.WriteByte(kv.Key);
                WriteTypedValue(ms, kv.Value);
            }
            return ms.ToArray();
        }

        public static byte[] WrapTcpFrame(byte[] payload)
        {
            int totalLen = 7 + payload.Length;
            byte[] frame = new byte[totalLen];
            frame[0] = 0xFB;
            frame[1] = (byte)(totalLen >> 24);
            frame[2] = (byte)(totalLen >> 16);
            frame[3] = (byte)(totalLen >> 8);
            frame[4] = (byte)totalLen;
            frame[5] = 0x00; // channel
            frame[6] = 0x01; // reliable flag
            Buffer.BlockCopy(payload, 0, frame, 7, payload.Length);
            return frame;
        }

        public static byte[] BuildTcpPing(int clientTickMs)
        {
            byte[] pkt = new byte[5];
            pkt[0] = 0xF0;
            pkt[1] = (byte)(clientTickMs >> 24);
            pkt[2] = (byte)(clientTickMs >> 16);
            pkt[3] = (byte)(clientTickMs >> 8);
            pkt[4] = (byte)clientTickMs;
            return pkt;
        }

        public static IncomingMessage? ReadNextTcpMessage(Stream stream)
        {
            byte[] head1 = new byte[1];
            int r = stream.Read(head1, 0, 1);
            if (r <= 0) return null;

            byte magic = head1[0];
            if (magic == 0xF0)
            {
                byte[] pingBody = new byte[8];
                if (!ReadExact(stream, pingBody, 0, 8))
                    return null;
                return new IncomingMessage
                {
                    IsPing = true,
                    PingServerTime = ReadInt32BE(pingBody, 0),
                    PingClientTime = ReadInt32BE(pingBody, 4)
                };
            }

            if (magic != 0xFB)
            {
                throw new InvalidDataException($"Unexpected Photon TCP frame byte 0x{magic:X2}");
            }

            byte[] lenHdr = new byte[6]; // 4 bytes totalLen + chan + flags
            if (!ReadExact(stream, lenHdr, 0, 6))
                return null;

            int totalLen = ReadInt32BE(lenHdr, 0);
            int payloadLen = totalLen - 7;
            if (payloadLen < 2 || payloadLen > 4 * 1024 * 1024)
            {
                throw new InvalidDataException($"Invalid Photon frame len={totalLen}");
            }

            byte[] payload = new byte[payloadLen];
            if (!ReadExact(stream, payload, 0, payloadLen))
                return null;

            return DecodePayload(payload);
        }

        public static IncomingMessage DecodePayload(byte[] data)
        {
            if (data.Length < 2 || data[0] != 0xF3)
                throw new InvalidDataException($"Invalid Photon message header len={data.Length}");

            int pos = 1;
            byte msgType = data[pos++];
            if (msgType == 0x01) // InitResponse
            {
                return new IncomingMessage { MsgType = 0x01, ReturnCode = pos < data.Length ? data[pos] : (short)0 };
            }

            if (msgType == 0x03 || msgType == 0x07) // OperationResponse / InternalOperationResponse
            {
                byte opCode = data[pos++];
                short retCode = ReadInt16BE(data, pos); pos += 2;
                object? dbgObj = ReadTypedValue(data, ref pos);
                var msg = new IncomingMessage
                {
                    MsgType = msgType,
                    Code = opCode,
                    ReturnCode = retCode,
                    DebugMessage = dbgObj as string
                };
                ReadParameterTable(data, ref pos, msg.Parameters);
                return msg;
            }

            if (msgType == 0x04) // EventData
            {
                byte evCode = data[pos++];
                var msg = new IncomingMessage
                {
                    MsgType = msgType,
                    Code = evCode
                };
                ReadParameterTable(data, ref pos, msg.Parameters);
                return msg;
            }

            return new IncomingMessage { MsgType = msgType };
        }

        private static bool ReadExact(Stream s, byte[] buf, int off, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = s.Read(buf, off + read, count - read);
                if (n <= 0) return false;
                read += n;
            }
            return true;
        }

        private static void ReadParameterTable(byte[] data, ref int pos, Dictionary<byte, object?> dst)
        {
            if (pos + 2 > data.Length) return;
            short count = ReadInt16BE(data, pos); pos += 2;
            for (int i = 0; i < count && pos < data.Length; i++)
            {
                byte key = data[pos++];
                object? val = ReadTypedValue(data, ref pos);
                dst[key] = val;
            }
        }

        private static void WriteTypedValue(MemoryStream ms, object? val)
        {
            if (val == null)
            {
                ms.WriteByte(0x2A); // Null '*'
                return;
            }
            switch (val)
            {
                case bool b:
                    ms.WriteByte(0x6F);
                    ms.WriteByte(b ? (byte)1 : (byte)0);
                    break;
                case byte by:
                    ms.WriteByte(0x62);
                    ms.WriteByte(by);
                    break;
                case short sh:
                    ms.WriteByte(0x6B);
                    WriteInt16BE(ms, sh);
                    break;
                case int iv:
                    ms.WriteByte(0x69);
                    WriteInt32BE(ms, iv);
                    break;
                case long lv:
                    ms.WriteByte(0x6C);
                    WriteInt64BE(ms, lv);
                    break;
                case float fv:
                    ms.WriteByte(0x66);
                    WriteFloatBE(ms, fv);
                    break;
                case double dv:
                    ms.WriteByte(0x64);
                    WriteDoubleBE(ms, dv);
                    break;
                case string sv:
                    ms.WriteByte(0x73);
                    WriteStringBody(ms, sv);
                    break;
                case byte[] bytes:
                    ms.WriteByte(0x78);
                    WriteInt32BE(ms, bytes.Length);
                    ms.Write(bytes, 0, bytes.Length);
                    break;
                case int[] ints:
                    ms.WriteByte(0x6E);
                    WriteInt32BE(ms, ints.Length);
                    for (int i = 0; i < ints.Length; i++) WriteInt32BE(ms, ints[i]);
                    break;
                case string[] strs:
                    ms.WriteByte(0x61); // StringArray
                    WriteInt16BE(ms, (short)strs.Length);
                    for (int i = 0; i < strs.Length; i++) WriteStringBody(ms, strs[i] ?? string.Empty);
                    break;
                case Hashtable ht:
                    ms.WriteByte(0x68);
                    WriteInt16BE(ms, (short)ht.Count);
                    foreach (DictionaryEntry de in ht)
                    {
                        WriteTypedValue(ms, de.Key);
                        WriteTypedValue(ms, de.Value);
                    }
                    break;
                case IDictionary<object, object?> dict:
                    ms.WriteByte(0x68);
                    WriteInt16BE(ms, (short)dict.Count);
                    foreach (var kv in dict)
                    {
                        WriteTypedValue(ms, kv.Key);
                        WriteTypedValue(ms, kv.Value);
                    }
                    break;
                default:
                    throw new NotSupportedException($"Unsupported GpBinary type {val.GetType().FullName}");
            }
        }

        private static object? ReadTypedValue(byte[] data, ref int pos)
        {
            if (pos >= data.Length) return null;
            byte typeCode = data[pos++];
            return ReadValueOfType(typeCode, data, ref pos);
        }

        private static object? ReadValueOfType(byte typeCode, byte[] data, ref int pos)
        {
            switch (typeCode)
            {
                case 0x00:
                case 0x2A: // Null
                    return null;
                case 0x6F: // Bool 'o'
                    return data[pos++] != 0;
                case 0x62: // Byte 'b'
                    return data[pos++];
                case 0x6B: // Short 'k'
                {
                    short v = ReadInt16BE(data, pos); pos += 2; return v;
                }
                case 0x69: // Int 'i'
                {
                    int v = ReadInt32BE(data, pos); pos += 4; return v;
                }
                case 0x6C: // Long 'l'
                {
                    long v = ReadInt64BE(data, pos); pos += 8; return v;
                }
                case 0x66: // Float 'f'
                {
                    byte[] tmp = { data[pos + 3], data[pos + 2], data[pos + 1], data[pos] };
                    pos += 4;
                    return BitConverter.ToSingle(tmp, 0);
                }
                case 0x64: // Double 'd'
                {
                    byte[] tmp = new byte[8];
                    for (int i = 0; i < 8; i++) tmp[7 - i] = data[pos + i];
                    pos += 8;
                    return BitConverter.ToDouble(tmp, 0);
                }
                case 0x73: // String 's'
                    return ReadStringBody(data, ref pos);
                case 0x78: // ByteArray 'x'
                {
                    int len = ReadInt32BE(data, pos); pos += 4;
                    byte[] arr = new byte[len];
                    Buffer.BlockCopy(data, pos, arr, 0, len);
                    pos += len;
                    return arr;
                }
                case 0x6E: // IntArray 'n'
                {
                    int len = ReadInt32BE(data, pos); pos += 4;
                    int[] arr = new int[len];
                    for (int i = 0; i < len; i++) { arr[i] = ReadInt32BE(data, pos); pos += 4; }
                    return arr;
                }
                case 0x61: // StringArray 'a'
                {
                    ushort len = (ushort)ReadInt16BE(data, pos); pos += 2;
                    string[] arr = new string[len];
                    for (int i = 0; i < len; i++) arr[i] = ReadStringBody(data, ref pos);
                    return arr;
                }
                case 0x79: // Array 'y'
                {
                    ushort len = (ushort)ReadInt16BE(data, pos); pos += 2;
                    byte elemType = data[pos++];
                    if (elemType == 0x73)
                    {
                        var arr = new string[len];
                        for (int i = 0; i < len; i++) arr[i] = ReadStringBody(data, ref pos);
                        return arr;
                    }
                    if (elemType == 0x69)
                    {
                        var arr = new int[len];
                        for (int i = 0; i < len; i++) { arr[i] = ReadInt32BE(data, pos); pos += 4; }
                        return arr;
                    }
                    if (elemType == 0x62)
                    {
                        var arr = new byte[len];
                        Buffer.BlockCopy(data, pos, arr, 0, len);
                        pos += len;
                        return arr;
                    }
                    var objs = new object?[len];
                    for (int i = 0; i < len; i++) objs[i] = ReadValueOfType(elemType, data, ref pos);
                    return objs;
                }
                case 0x7A: // ObjectArray 'z'
                {
                    ushort len = (ushort)ReadInt16BE(data, pos); pos += 2;
                    var objs = new object?[len];
                    for (int i = 0; i < len; i++) objs[i] = ReadTypedValue(data, ref pos);
                    return objs;
                }
                case 0x68: // Hashtable 'h'
                {
                    ushort count = (ushort)ReadInt16BE(data, pos); pos += 2;
                    var ht = new Dictionary<object, object?>();
                    for (int i = 0; i < count; i++)
                    {
                        object? k = ReadTypedValue(data, ref pos);
                        object? v = ReadTypedValue(data, ref pos);
                        if (k != null) ht[k] = v;
                    }
                    return ht;
                }
                case 0x44: // Dictionary 'D'
                {
                    byte kt = data[pos++];
                    byte vt = data[pos++];
                    ushort count = (ushort)ReadInt16BE(data, pos); pos += 2;
                    var dict = new Dictionary<object, object?>();
                    for (int i = 0; i < count; i++)
                    {
                        object? k = kt == 0 || kt == 0x2A ? ReadTypedValue(data, ref pos) : ReadValueOfType(kt, data, ref pos);
                        object? v = vt == 0 || vt == 0x2A ? ReadTypedValue(data, ref pos) : ReadValueOfType(vt, data, ref pos);
                        if (k != null) dict[k] = v;
                    }
                    return dict;
                }
                case 0x63: // CustomType 'c'
                {
                    if (pos + 3 > data.Length) return Array.Empty<byte>();
                    pos++; // customTypeCode
                    short len = ReadInt16BE(data, pos); pos += 2;
                    if (len < 0) len = 0;
                    int avail = Math.Min((int)len, Math.Max(0, data.Length - pos));
                    byte[] arr = new byte[avail];
                    if (avail > 0) Buffer.BlockCopy(data, pos, arr, 0, avail);
                    pos += avail;
                    return arr;
                }
                default:
                    throw new NotSupportedException($"Unsupported GpBinary type code 0x{typeCode:X2} at pos={pos - 1}");
            }
        }

        private static string ReadStringBody(byte[] data, ref int pos)
        {
            ushort len = (ushort)ReadInt16BE(data, pos); pos += 2;
            string s = Encoding.UTF8.GetString(data, pos, len);
            pos += len;
            return s;
        }

        private static void WriteStringBody(MemoryStream ms, string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s);
            WriteInt16BE(ms, (short)b.Length);
            ms.Write(b, 0, b.Length);
        }

        private static short ReadInt16BE(byte[] b, int o) => (short)((b[o] << 8) | b[o + 1]);
        private static int ReadInt32BE(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
        private static long ReadInt64BE(byte[] b, int o) =>
            ((long)ReadInt32BE(b, o) << 32) | (uint)ReadInt32BE(b, o + 4);

        private static void WriteInt16BE(MemoryStream ms, short v)
        {
            ms.WriteByte((byte)(v >> 8));
            ms.WriteByte((byte)v);
        }

        private static void WriteInt32BE(MemoryStream ms, int v)
        {
            ms.WriteByte((byte)(v >> 24));
            ms.WriteByte((byte)(v >> 16));
            ms.WriteByte((byte)(v >> 8));
            ms.WriteByte((byte)v);
        }

        private static void WriteInt64BE(MemoryStream ms, long v)
        {
            WriteInt32BE(ms, (int)(v >> 32));
            WriteInt32BE(ms, (int)v);
        }

        private static void WriteFloatBE(MemoryStream ms, float v)
        {
            byte[] b = BitConverter.GetBytes(v);
            ms.WriteByte(b[3]); ms.WriteByte(b[2]); ms.WriteByte(b[1]); ms.WriteByte(b[0]);
        }

        private static void WriteDoubleBE(MemoryStream ms, double v)
        {
            byte[] b = BitConverter.GetBytes(v);
            for (int i = 7; i >= 0; i--) ms.WriteByte(b[i]);
        }
    }
}
