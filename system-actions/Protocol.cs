using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Amadeus.Actions
{
    // No polymorphic deserialization of command text. In particular, duplicate keys,
    // nested objects, arrays, null, number coercion and extension fields are invalid.
    internal sealed class Request
    {
        readonly Dictionary<string, object> fields = new Dictionary<string, object>(StringComparer.Ordinal);
        internal string Action { get { return Text("action"); } }
        internal string Text(string key) { object v; return fields.TryGetValue(key, out v) ? (string)v : null; }
        internal int Number(string key) { return (int)fields[key]; }
        internal bool Flag(string key) { return (bool)fields[key]; }
        internal bool Has(string key) { return fields.ContainsKey(key); }

        // Optional parameters have a leading '?'. The same table powers the local help.
        internal static readonly Dictionary<string, string> Specs = new Dictionary<string, string>
        {
            {"help", ""}, {"app.list", ""}, {"app.open", "id:app"},
            {"app.related", "ext:extension"}, {"folder.list", ""}, {"folder.open", "id:folder"},
            {"icon.list", ""}, {"icon.find", "name:label"},
            {"window.list", ""}, {"window.focus", "id:token"}, {"window.minimize", "id:token"},
            {"window.maximize", "id:token"}, {"window.restore", "id:token"},
            {"window.left", "id:token"}, {"window.right", "id:token"}, {"window.undo", "id:token"},
            {"audio.status", ""}, {"audio.volume", "percent:percent"}, {"audio.mute", "muted:bool"},
            {"brightness.status", ""}, {"brightness.set", "percent:percent"}, {"media.status", ""},
            {"media.control", "command:play|pause|previous|next"},
            {"file.sample", ""}, {"file.search", "dir:dir ?name:label ?ext:extension ?since:day ?until:day"},
            {"file.copy", "dir:dir name:label to:dir"}, {"file.move", "dir:dir name:label to:dir"},
            {"file.rename", "dir:dir name:label newName:label"}, {"file.classify", "dir:dir name:label"},
            {"file.restore", ""}, {"file.batch", "dir:dir"},
            {"mode.focus", "?minutes:minutes"}, {"mode.rest", "?minutes:minutes"},
            {"note.add", "text:body"}, {"note.list", ""}, {"note.remove", "id:token"},
            {"timer.start", "seconds:seconds ?text:body"}, {"timer.list", ""}, {"timer.cancel", "id:token"},
            {"reminder.add", "at:instant text:body"}, {"reminder.list", ""}, {"reminder.cancel", "id:token"},
            {"app.uninstall", "name:label"}, {"window.close", "id:token"},
            {"system.shutdown", ""}, {"system.restart", ""}, {"settings.preview", "page:sound|display|apps|power"}
        };

        internal static bool ValidText(string value, int max)
        {
            if (String.IsNullOrWhiteSpace(value) || value.Length > max || value.Trim() != value) return false;
            for (int i = 0; i < value.Length; ++i)
            {
                if (Char.IsSurrogate(value[i]) && !Char.IsSurrogatePair(value, i)) return false;
                UnicodeCategory c = CharUnicodeInfo.GetUnicodeCategory(value, i);
                if (c == UnicodeCategory.Control || c == UnicodeCategory.Format ||
                    c == UnicodeCategory.LineSeparator || c == UnicodeCategory.ParagraphSeparator) return false;
                if (Char.IsSurrogate(value[i])) ++i;
            }
            return true;
        }

        static bool Valid(string rule, object value)
        {
            var text = value as string;
            if (rule == "bool") return value is bool;
            if (value is int)
            {
                int n = (int)value;
                return rule == "percent" && n >= 0 && n <= 100 ||
                    rule == "seconds" && n >= 1 && n <= 86400 ||
                    rule == "minutes" && n >= 1 && n <= 180;
            }
            if (!ValidText(text, 240)) return false;
            DateTime dt;
            switch (rule)
            {
                case "label": return text.Length <= 120 && text.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0;
                case "body": return true;
                case "token": return Regex.IsMatch(text, @"\A[a-f0-9]{32}\z");
                case "app": return Catalog.HasApp(text);
                case "folder": return Catalog.HasFolder(text);
                case "dir":
                    try { Amadeus.Organization.Validate(text); return true; }
                    catch (InvalidOperationException) { return false; }
                case "extension": return Regex.IsMatch(text, @"\A\.[0-9a-zA-Z]{1,11}\z");
                case "day": case "instant":
                    return DateTime.TryParseExact(text, rule == "day" ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out dt);
                default: return rule.Contains("|") && rule.Split('|').Contains(text);
            }
        }

        internal static Request Parse(string raw, out string missing)
        {
            missing = null;
            if (String.IsNullOrEmpty(raw) || raw.Length > 4096) throw new FormatException();
            var reader = new FlatJson(raw);
            var r = new Request();
            reader.Expect('{');
            do
            {
                string key = reader.String();
                if (r.fields.ContainsKey(key) || r.fields.Count >= 6) throw new FormatException();
                reader.Expect(':');
                r.fields.Add(key, reader.Scalar());
            } while (reader.Take(','));
            reader.Expect('}');
            string spec;
            if (!reader.End || !(r.fields.ContainsKey("action") && r.fields["action"] is string) ||
                !Specs.TryGetValue(r.Action, out spec)) throw new FormatException();
            int seen = 1;
            foreach (var item in spec.Split(new[] {' '}, StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = item.TrimStart('?').Split(':');
                object value;
                if (r.fields.TryGetValue(pair[0], out value))
                {
                    if (!Valid(pair[1], value)) throw new FormatException();
                    ++seen;
                }
                else if (item[0] != '?' && missing == null) missing = pair[0];
            }
            if (seen != r.fields.Count) throw new FormatException();
            if (r.Action == "file.search" && seen == 2 && missing == null) missing = "name / ext / since / until";
            return r;
        }

        sealed class FlatJson
        {
            readonly string s;
            int i;
            internal FlatJson(string input) { s = input; }
            void Space() { while (i < s.Length && " \n\r\t".IndexOf(s[i]) != -1) ++i; }
            internal bool End { get { Space(); return i == s.Length; } }
            internal bool Take(char c) { Space(); if (i >= s.Length || s[i] != c) return false; ++i; return true; }
            internal void Expect(char c) { if (!Take(c)) throw new FormatException(); }
            internal string String()
            {
                Expect('"');
                var b = new StringBuilder();
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') return b.ToString();
                    if (c < 32) throw new FormatException();
                    if (c == '\\')
                    {
                        if (i >= s.Length) throw new FormatException();
                        c = s[i++];
                        // Escaped control codes would never be valid parameter values.
                        if (c == 'u' && i + 4 <= s.Length)
                        {
                            ushort n;
                            if (!UInt16.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier,
                                                CultureInfo.InvariantCulture, out n)) throw new FormatException();
                            c = (char)n;
                            i += 4;
                        }
                        else if (c != '"' && c != '\\' && c != '/') throw new FormatException();
                    }
                    b.Append(c);
                }
                throw new FormatException();
            }
            internal object Scalar()
            {
                Space();
                if (i < s.Length && s[i] == '"') return String();
                int start = i;
                while (i < s.Length && " \r\n\t,}".IndexOf(s[i]) < 0) ++i;
                var part = s.Substring(start, i - start);
                if (part == "true") return true;
                if (part == "false") return false;
                if (!Regex.IsMatch(part, @"\A(?:0|[1-9][0-9]{0,4})\z")) throw new FormatException();
                return Int32.Parse(part, CultureInfo.InvariantCulture);
            }
        }
    }

    public sealed class Reply
    {
        public string Status { get; private set; }
        public string Message { get; private set; }
        public string Action { get; private set; }
        public object Data { get; private set; }
        public Motion Motion { get; private set; }
        internal Func<Reply> Commit;
        internal Reply Tag(string action) { Action = action; Motion = Motion.Map(action, Status); return this; }
        Reply(string status, string message, object data = null) { Status = status; Message = message; Data = data; }
        internal static Reply Read(string message, object data = null) { return new Reply("read", message, data); }
        internal static Reply Ask(string message, Func<Reply> commit, object data = null)
        { return new Reply("confirm", message, data) { Commit = commit }; }
        internal static Reply Preview(string message, object data = null) { return new Reply("preview", message, data); }
        internal static Reply Done(string message, object data = null) { return new Reply("done", message, data); }
        internal static Reply Undone(string message) { return new Reply("undone", message); }
        internal static Reply Noop(string message) { return new Reply("noop", message); }
        internal static Reply Fail(string message) { return new Reply("failed", message); }
        internal static Reply Pending(string message) { return new Reply("pending", message); }
        internal static Reply Refuse(string message) { return new Reply("refused", message); }
        internal static Reply Clarify(string message, object data = null) { return new Reply("clarify", message, data); }
        internal static Reply Cancelled() { return new Reply("cancelled", "已取消，未提交。"); }
        internal static Reply Due(string message, object data) { return new Reply("due", message, data); }
        public string ToJson() { return new JavaScriptSerializer().Serialize(this); }
    }
}
