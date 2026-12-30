using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace OsuVR
{
    // 存档边界先检查 JSON 类型、重复键和尾随数据，避免宽松反序列化悄悄丢弃字段。
    internal static class PlayerArchiveJson
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        internal static byte[] Encode(string text) => Utf8.GetBytes(text);

        internal static string Decode(byte[] bytes)
        {
            int start = Utf8Start(bytes);
            return Utf8.GetString(bytes, start, bytes.Length - start);
        }

        private static int Utf8Start(byte[] bytes) =>
            bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191 ? 3 : 0;

        // 保护可识别的新版根字段，后面的正文、重复字段或坏 UTF-8 不影响该判断。
        internal static bool HasNewerVersion(byte[] bytes, int supported)
        {
            using var stream = new MemoryStream(bytes, false);
            using var reader = new StreamReader(stream, Encoding.UTF8, true);
            return new Reader(reader.ReadToEnd()).HasNewerVersion(supported);
        }

        internal sealed class LimitExceededException : Exception
        {
            internal LimitExceededException()
                : base("JSON 超出结构限制") { }
        }

        internal static Dictionary<string, object> Read(byte[] bytes) =>
            Object(new Reader(Decode(bytes)).Read());

        internal static Dictionary<string, object> Object(object token) =>
            token as Dictionary<string, object> ?? throw new InvalidDataException("需要 JSON 对象");

        internal static List<object> Array(object token) =>
            token as List<object> ?? throw new InvalidDataException("需要 JSON 数组");

        internal static string String(object token) =>
            token as string ?? throw new InvalidDataException("需要 JSON 字符串");

        internal static long Integer(object token)
        {
            if (
                token is Number number
                && long.TryParse(
                    number.Text,
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,
                    out long value
                )
            )
                return value;
            throw new InvalidDataException("需要范围内的 JSON 整数");
        }

        internal static double Decimal(object token)
        {
            if (
                token is Number number
                && double.TryParse(
                    number.Text,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double value
                )
                && !double.IsNaN(value)
                && !double.IsInfinity(value)
            )
                return value;
            throw new InvalidDataException("需要有限的 JSON 数字");
        }

        internal static object Field(this Dictionary<string, object> obj, string name) =>
            obj.TryGetValue(name, out object value)
                ? value
                : throw new InvalidDataException("存档缺少字段 " + name);

        internal static void Fields(this Dictionary<string, object> obj, params string[] names)
        {
            if (obj.Count != names.Length)
                throw new InvalidDataException("存档字段数量错误");
            foreach (string name in names)
                obj.Field(name);
        }

        private readonly struct Number
        {
            internal readonly string Text;

            internal Number(string text) => Text = text;
        }

        private sealed class Reader
        {
            private readonly string text;
            private int cursor;
            private int values;

            internal Reader(string text) => this.text = text;

            internal object Read()
            {
                object value = Value(0);
                Space();
                if (cursor != text.Length)
                    throw Invalid();
                return value;
            }

            internal bool HasNewerVersion(int supported)
            {
                Space();
                if (!Take('{'))
                    return false;
                int depth = 1;
                while (cursor < text.Length && depth > 0)
                {
                    int start = cursor;
                    switch (text[cursor++])
                    {
                        case '{':
                        case '[':
                            depth++;
                            break;
                        case '}':
                        case ']':
                            depth--;
                            break;
                        case '"':
                            while (cursor < text.Length)
                            {
                                char value = text[cursor++];
                                if (value == '"')
                                    break;
                                if (value == '\\' && cursor < text.Length)
                                    cursor++;
                            }
                            if (
                                depth == 1
                                && IsVersionKey(start, cursor)
                                && IsLaterVersion(supported)
                            )
                                return true;
                            break;
                    }
                }
                return false;
            }

            private bool IsVersionKey(int start, int end)
            {
                int length = end - start;
                if (
                    length == 9
                    && string.CompareOrdinal(text, start, "\"version\"", 0, length) == 0
                )
                    return true;
                if (length <= 9 || length > 44 || text.IndexOf('\\', start, length) < 0)
                    return false;
                try
                {
                    return new Reader(text.Substring(start, length)).Quoted() == "version";
                }
                catch (InvalidDataException)
                {
                    return false;
                }
            }

            private bool IsLaterVersion(int supported)
            {
                int start = cursor;
                try
                {
                    Space();
                    if (!Take(':'))
                        return false;
                    Space();
                    string value = ReadNumber().Text;
                    if (value[0] == '-')
                        return false;
                    if (
                        double.TryParse(
                            value,
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out double parsed
                        )
                    )
                        return parsed > supported;
                    return value.Length > 19 && value.IndexOfAny(new[] { '.', 'e', 'E' }) < 0;
                }
                catch (InvalidDataException)
                {
                    return false;
                }
                finally
                {
                    cursor = start;
                }
            }

            private object Value(int depth)
            {
                Space();
                if (depth > 32 || ++values > 400_000)
                    throw new LimitExceededException();
                if (cursor == text.Length)
                    throw Invalid();
                switch (text[cursor])
                {
                    case '{':
                        return Map(depth);
                    case '[':
                        return List(depth);
                    case '"':
                        return Quoted();
                    case 't':
                        Literal("true");
                        return true;
                    case 'f':
                        Literal("false");
                        return false;
                    case 'n':
                        Literal("null");
                        return null;
                    default:
                        return ReadNumber();
                }
            }

            private object Map(int depth)
            {
                cursor++;
                var map = new Dictionary<string, object>(StringComparer.Ordinal);
                Space();
                if (Take('}'))
                    return map;
                do
                {
                    Space();
                    string key = Quoted();
                    Space();
                    Require(':');
                    if (!map.TryAdd(key, Value(depth + 1)))
                        throw new InvalidDataException("JSON 字段重复");
                    Space();
                } while (Take(','));
                Require('}');
                return map;
            }

            private object List(int depth)
            {
                cursor++;
                var list = new List<object>();
                Space();
                if (Take(']'))
                    return list;
                do
                {
                    list.Add(Value(depth + 1));
                    Space();
                } while (Take(','));
                Require(']');
                return list;
            }

            private string Quoted()
            {
                Require('"');
                var value = new StringBuilder();
                while (!Take('"'))
                {
                    if (cursor == text.Length || text[cursor] < ' ')
                        throw Invalid();
                    char next = text[cursor++];
                    if (next == '\\')
                        next = Escaped();
                    value.Append(next);
                }
                // UTF-8 解码已拒绝原始代理字符，转义形式同样必须配对。
                for (int i = 0; i < value.Length; i++)
                {
                    if (!char.IsSurrogate(value[i]))
                        continue;
                    if (i + 1 == value.Length || !char.IsSurrogatePair(value[i], value[i + 1]))
                        throw Invalid();
                    i++;
                }
                return value.ToString();
            }

            private char Escaped()
            {
                if (cursor == text.Length)
                    throw Invalid();
                switch (text[cursor++])
                {
                    case '"':
                        return '"';
                    case '\\':
                        return '\\';
                    case '/':
                        return '/';
                    case 'b':
                        return '\b';
                    case 'f':
                        return '\f';
                    case 'n':
                        return '\n';
                    case 'r':
                        return '\r';
                    case 't':
                        return '\t';
                    case 'u':
                        return UnicodeEscape();
                }
                throw Invalid();
            }

            private char UnicodeEscape()
            {
                if (cursor + 4 > text.Length)
                    throw Invalid();
                int code = 0;
                for (int i = 0; i < 4; i++)
                {
                    char digit = text[cursor++];
                    int value;
                    if (digit >= '0' && digit <= '9')
                        value = digit - '0';
                    else if (digit >= 'a' && digit <= 'f')
                        value = digit - 'a' + 10;
                    else if (digit >= 'A' && digit <= 'F')
                        value = digit - 'A' + 10;
                    else
                        throw Invalid();
                    code = (code << 4) | value;
                }
                return (char)code;
            }

            private Number ReadNumber()
            {
                int start = cursor;
                Take('-');
                if (!Take('0'))
                    Digits();
                if (Take('.'))
                    Digits();
                if (Take('e') || Take('E'))
                {
                    if (!Take('-'))
                        Take('+');
                    Digits();
                }
                return new Number(text.Substring(start, cursor - start));
            }

            private void Digits()
            {
                int start = cursor;
                while (cursor < text.Length && text[cursor] >= '0' && text[cursor] <= '9')
                    cursor++;
                if (start == cursor)
                    throw Invalid();
            }

            private void Literal(string expected)
            {
                if (
                    cursor + expected.Length > text.Length
                    || string.CompareOrdinal(text, cursor, expected, 0, expected.Length) != 0
                )
                    throw Invalid();
                cursor += expected.Length;
            }

            private void Space()
            {
                while (cursor < text.Length)
                {
                    char value = text[cursor];
                    if (value != ' ' && value != '\r' && value != '\n' && value != '\t')
                        return;
                    cursor++;
                }
            }

            private bool Take(char value)
            {
                if (cursor == text.Length || text[cursor] != value)
                    return false;
                cursor++;
                return true;
            }

            private void Require(char value)
            {
                if (!Take(value))
                    throw Invalid();
            }

            private static InvalidDataException Invalid() =>
                new InvalidDataException("JSON 格式无效");
        }
    }
}
