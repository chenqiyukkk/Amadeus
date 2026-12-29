using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Amadeus.ClearUI
{
    // Physical pixels throughout. All string offsets index the unwrapped original.
    public sealed class ClearTranscript : Control
    {
        const TextFormatFlags Format = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping |
            TextFormatFlags.PreserveGraphicsTranslateTransform;
        const string CannotStart = "，。！？、：；）】》」』〉〕〗”’﹏…％～・ー〜っゃゅょャュョッァィゥェォ,.!?;:)]}%";
        const string CannotEnd = "（【《「『〈〔〖“‘([{";

        sealed class Row
        {
            internal int Start, X, Y, W, H, Advance;
            internal bool Japanese;
            internal string Value;
            internal int End { get { return Start + Value.Length; } }
        }

        readonly ClearChat owner;
        readonly GlassSurface.ReadingField field = new GlassSurface.ReadingField();
        readonly List<Rectangle> visibleRows = new List<Rectangle>();
        readonly List<Row> rows = new List<Row>();
        Bitmap fadeTop,fadeBottom;
        Rectangle lastArea;
        GlassSurface lastSurface;
        string question, answer = "", japanese = "";
        bool pending, info, dirty = true, dragging, selecting;
        float scale;
        Font body, translation;
        int offset, maximum, wheel, grab, anchor, caret, leading, rightEdge;
        int markTop, markLength;

        internal ClearTranscript(ClearChat owner)
        {
            if (owner == null) throw new ArgumentNullException("owner");
            this.owner = owner;
            SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            TabStop = true;
            AccessibleName = "对话内容";
            AccessibleDescription = "上下键滚动，拖动选择文字，Ctrl+A 全选，Ctrl+C 复制。";
            AccessibleRole = AccessibleRole.Text;
        }

        public override string Text
        {
            get { return base.Text; }
            set { Present(null, value, null, false, true); }
        }

        internal void Present(string question, string answer, string japanese, bool pending, bool info)
        {
            answer = answer ?? "";
            japanese = japanese ?? "";
            if (this.question == question && this.answer == answer && this.japanese == japanese &&
                this.pending == pending && this.info == info) return;
            var content = new List<string>();
            if (!String.IsNullOrEmpty(question)) content.Add(question);
            if (answer.Length > 0) content.Add(answer);
            if (japanese.Length > 0) content.Add(japanese);
            string value = String.Join("\r\n", content);
            this.question = question;
            this.answer = answer;
            this.japanese = japanese;
            this.pending = pending;
            this.info = info;
            if (value != base.Text)
            {
                offset = wheel = anchor = caret = 0;
                if (dragging || selecting) Capture = false;
                rows.Clear();
            }
            dirty = true;
            base.Text = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }

        public int ScrollOffset { get { EnsureLayout(); return offset; } }
        public int MaxScroll { get { EnsureLayout(); return maximum; } }
        public void ScrollTo(int physicalOffset)
        {
            EnsureLayout();
            int next = Math.Max(0, Math.Min(physicalOffset, maximum));
            if (offset == next) return;
            offset = next;
            Invalidate();
        }

        int Px(float dip) { return Math.Max(1, (int)Math.Round(dip * scale)); }

        protected override void OnSizeChanged(EventArgs e)
        {
            dirty = true;
            base.OnSizeChanged(e);
        }

        void EnsureLayout()
        {
            if (owner == null || (!dirty && scale == owner.ScaleFactor)) return;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp)) LayoutText(g);
        }

        void LayoutText(Graphics g)
        {
            if (!dirty && scale == owner.ScaleFactor) return;
            int first = -1;
            bool atEnd = offset > 0 && offset == maximum;
            if (offset > 0)
                foreach (Row r in rows)
                    if (r.Y + r.H > offset) { first = r.Start; break; }
            if (body == null || scale != owner.ScaleFactor)
            {
                scale = owner.ScaleFactor;
                if (body != null) body.Dispose();
                if (translation != null) translation.Dispose();
                body = new Font("Microsoft YaHei UI", 15f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
                translation = new Font("Meiryo", 13.5f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            rows.Clear();
            int y = Px(15), start = 0;
            leading = Math.Max(Px(24), Measure(g, "字Aa", body).Height);
            rightEdge = Width - Px(16);
            markLength = 0;
            if (!String.IsNullOrEmpty(question))
            {
                markTop = y + (leading - Px(15)) / 2;
                markLength = Px(15);
                y = Section(g, question, start, y, true, false);
                y += Px(18);
                start = question.Length + 2;
            }
            if (answer.Length > 0)
            {
                y = Section(g, answer, start, y, false, false);
                start += answer.Length + 2;
            }
            if (pending && !answer.EndsWith("…", StringComparison.Ordinal) &&
                !answer.EndsWith("...", StringComparison.Ordinal))
            {
                // A purely visual wait indicator doesn't enter selection or the clipboard.
                Row last = rows.Count == 0 ? null : rows[rows.Count - 1];
                bool inline = last != null && answer.Length != 0 &&
                    last.X + last.W + Px(30) <= rightEdge;
                rows.Add(new Row { Start = Math.Max(0, start - 2), W = Px(21),
                    X = inline ? last.X + last.W + Px(7) : Px(17),
                    Y = inline ? last.Y + (last.H - Px(4)) / 2 : y + (leading - Px(4)) / 2,
                    H = Px(4), Advance = leading, Value = "" });
                if (!inline) y += leading;
            }
            if (japanese.Length > 0)
                y = Section(g, japanese, start, y + Px(11), false, true);
            maximum = Math.Max(0, y + Px(12) - Height);
            if (atEnd) offset = maximum;
            else if (first >= 0)
                foreach (Row r in rows)
                    if (r.End >= first) { offset = r.Y; break; }
            offset = Math.Min(offset, maximum);
            dirty = false;
        }

        static Size Measure(Graphics g, string s, Font font)
        {
            return TextRenderer.MeasureText(g, s, font, Size.Empty, Format);
        }

        int Section(Graphics g, string s, int origin, int y, bool right, bool jp)
        {
            Font font = jp ? translation : body;
            int h = Measure(g, "字Aa", font).Height;
            int advance = jp ? Math.Max(Px(22), h) : leading;
            int endX = rightEdge - (right ? Px(10) : 0);
            int available = Math.Max(1, endX - Px(right ? 32 : 17) - 1);
            int pos = 0;
            while (pos < s.Length)
            {
                int end = pos;
                while (end < s.Length && s[end] != '\n' && s[end] != '\r') end++;
                if (pos == end) y += advance;
                else
                {
                    string part = s.Substring(pos, end - pos);
                    int[] boundaries = StringInfo.ParseCombiningCharacters(part);
                    int i = 0;
                    while (i < boundaries.Length)
                    {
                        int from = boundaries[i];
                        int stop = Wrap(g, part, boundaries, i, font, available);
                        int to = stop == boundaries.Length ? part.Length : boundaries[stop];
                        string line = part.Substring(from, to - from);
                        int w = Measure(g, line, font).Width;
                        rows.Add(new Row { Start = origin + pos + from, Value = line, W = w, H = h,
                            Advance = advance, X = right ? endX - w : Px(17),
                            Y = y + (advance - h) / 2, Japanese = jp });
                        y += advance;
                        i = stop;
                    }
                }
                if (end == s.Length) break;
                pos = end + ((s[end] == '\r' && end + 1 < s.Length && s[end + 1] == '\n') ? 2 : 1);
            }
            return y;
        }

        static bool Word(char c)
        {
            return c <= 127 && (Char.IsLetterOrDigit(c) || c == '_' || c == '-');
        }

        static int Wrap(Graphics g, string s, int[] b, int i, Font f, int width)
        {
            int start = b[i], lo = i + 1, hi = Math.Min(i + 16, b.Length);
            // Keep measured substrings bounded even for an entire paragraph without spaces.
            while (hi < b.Length && Measure(g, s.Substring(start, b[hi] - start), f).Width <= width)
            {
                lo = hi;
                hi = Math.Min(b.Length, i + (hi - i) * 2);
            }
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                int end = mid == b.Length ? s.Length : b[mid];
                if (Measure(g, s.Substring(start, end - start), f).Width <= width) lo = mid;
                else hi = mid - 1;
            }
            if (lo == b.Length) return lo;
            int cut = lo;
            while (cut > i + 1 && (CannotStart.IndexOf(s[b[cut]]) >= 0 ||
                CannotEnd.IndexOf(s[b[cut - 1]]) >= 0)) cut--;
            int word = cut;
            while (word > i && Word(s[b[word]]) && Word(s[b[word - 1]])) word--;
            if (word > i && cut - word <= (lo - i) / 3 &&
                CannotEnd.IndexOf(s[b[word - 1]]) < 0) cut = word;
            return cut;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            owner.PaintSlice(e.Graphics, Bounds);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            LayoutText(g);
            visibleRows.Clear();
            foreach (Row r in rows)
                if (r.Y + r.H > offset && r.Y - offset < Height)
                    visibleRows.Add(new Rectangle(r.X, r.Y - offset, r.W, r.H));
            var source = owner.Surface;
            if(source == null || source.Card.Size != owner.ClientSize || !owner.ClientRectangle.Contains(Bounds))
                return;
            if(lastSurface != source || lastArea != Bounds){
                ReleaseEdges();
                lastSurface = source;
                lastArea = Bounds;
            }
            field.Apply(g, source, Bounds, visibleRows);
            int begin = Math.Min(anchor, caret), end = Math.Max(anchor, caret);
            foreach (Row r in rows)
            {
                Rectangle box = new Rectangle(r.X, r.Y - offset, r.W, r.H);
                if (box.Bottom <= 0 || box.Top >= Height) continue;
                Color ink = field.Foreground(r.Japanese);
                if (r.Value.Length == 0)
                {
                    int d = Px(4);
                    var savedMode = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var brush = new SolidBrush(ink))
                        for (int j = 0; j < 3; j++)
                            g.FillEllipse(brush, box.X + j * Px(8), box.Y + (box.Height - d) / 2, d, d);
                    g.SmoothingMode = savedMode;
                    continue;
                }
                Font font = r.Japanese ? translation : body;
                TextRenderer.DrawText(g, r.Value, font, box.Location, ink, Format);
                if (begin < end && begin < r.End && end > r.Start)
                {
                    int x1 = TextX(g, r, begin), x2 = TextX(g, r, end);
                    Rectangle selected = Rectangle.FromLTRB(x1, box.Top, x2, box.Bottom);
                    var saved = g.Save();
                    g.SetClip(selected, CombineMode.Intersect);
                    g.FillRectangle(SystemBrushes.Highlight, selected);
                    TextRenderer.DrawText(g, r.Value, font, box.Location, SystemColors.HighlightText, Format);
                    g.Restore(saved);
                }
            }
            if (markLength > 0 && markTop - offset < Height && markTop + markLength > offset)
                DrawBar(g, new Rectangle(rightEdge - Px(2.5f), markTop - offset, Px(2.5f), markLength), 150);
            if(maximum > 0 && !owner.HighContrast && Height > 10){
                if(offset > 0) {
                    if(fadeTop == null)fadeTop = source.ScrollEdge(Bounds,true);
                    g.DrawImageUnscaled(fadeTop,0,0);
                }
                if(offset < maximum) {
                    if(fadeBottom == null)fadeBottom = source.ScrollEdge(Bounds,false);
                    g.DrawImageUnscaled(fadeBottom,0,Height-fadeBottom.Height);
                }
            }
            if (maximum > 0) DrawBar(g, Thumb(), dragging ? 185 : 95);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -1, -1));
            base.OnPaint(e);
        }

        void DrawBar(Graphics g, Rectangle area, int alpha)
        {
            if (area.Height < 1 || area.Width < 1) return;
            Rectangle translated = area;
            translated.Offset(Location);
            Color ink = owner.Ink(translated, true);
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float x = area.X + area.Width * .5f, d = Math.Min(area.Width, area.Height) * .5f;
            using (var p = new Pen(Color.FromArgb(owner.HighContrast ? 255 : alpha, ink), d * 2))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                g.DrawLine(p, x, area.Y + d, x, area.Bottom - d);
            }
            g.SmoothingMode = old;
        }

        int Track { get { return Math.Max(1, Height - Px(16)); } }
        Rectangle Thumb()
        {
            int h = Math.Min(Track, Math.Max(Px(18), (int)(Track * (double)Height / (Height + maximum))));
            int y = Px(8) + (int)Math.Round((Track - h) * (double)offset / Math.Max(1, maximum));
            return new Rectangle(Width - Px(7), y, Px(3), h);
        }

        int TextX(Graphics g, Row r, int index)
        {
            if (index <= r.Start) return r.X;
            if (index >= r.End) return r.X + r.W;
            return r.X + Measure(g, r.Value.Substring(0, index - r.Start), r.Japanese ? translation : body).Width;
        }

        int Hit(Point point)
        {
            if (rows.Count == 0) return 0;
            int y = point.Y + offset;
            Row line = rows[0];
            foreach (Row row in rows)
            {
                line = row;
                if (row.Y + row.H + (row.Advance - row.H) / 2 >= y) break;
            }
            if (point.X <= line.X) return line.Start;
            if (point.X >= line.X + line.W) return line.End;
            using (var g = CreateGraphics())
            {
                int prev = line.Start, x = line.X;
                foreach (int boundary in StringInfo.ParseCombiningCharacters(line.Value))
                {
                    int at = line.Start + boundary;
                    int next = TextX(g, line, at);
                    if (point.X < (x + next) / 2) return prev;
                    x = next;
                    prev = at;
                }
                return point.X < (x + line.X + line.W) / 2 ? prev : line.End;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            EnsureLayout();
            if (maximum > 0 && e.X >= Width - Px(13))
            {
                Rectangle thumb = Thumb();
                if (e.Y < thumb.Top || e.Y >= thumb.Bottom)
                {
                    ScrollTo(offset + (e.Y < thumb.Top ? -1 : 1) * Math.Max(leading, Height - leading));
                    return;
                }
                dragging = true;
                grab = e.Y - thumb.Y;
            }
            else
            {
                selecting = true;
                caret = Hit(e.Location);
                if ((ModifierKeys & Keys.Shift) == 0) anchor = caret;
            }
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            EnsureLayout();
            Cursor = dragging || (!selecting && maximum > 0 && e.X >= Width - Px(13))
                ? Cursors.Default : Cursors.IBeam;
            if (dragging)
                ScrollTo((int)Math.Round((e.Y - grab - Px(8)) * (double)maximum / Math.Max(1, Track - Thumb().Height)));
            else if (selecting)
            {
                if (e.Y < 0 || e.Y >= Height) ScrollTo(offset + (e.Y < 0 ? -leading : leading));
                int value = Hit(e.Location);
                if (caret != value) { caret = value; Invalidate(); }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && (dragging || selecting)) Capture = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) { dragging = selecting = false; Invalidate(); }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            EnsureLayout();
            wheel += e.Delta;
            int lines = SystemInformation.MouseWheelScrollLines;
            int step = lines < 0 ? Math.Max(leading, Height - leading) : lines * leading;
            ScrollTo(offset - wheel / 120 * step);
            wheel %= 120;
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.PageUp: case Keys.PageDown:
                case Keys.Home: case Keys.End: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            EnsureLayout();
            int page = Math.Max(leading, Height - leading);
            switch (e.KeyData)
            {
                case Keys.Control | Keys.A: anchor = 0; caret = Text.Length; Invalidate(); break;
                case Keys.Control | Keys.C:
                    if (anchor != caret)
                    {
                        string selected = Text.Substring(Math.Min(anchor, caret), Math.Abs(caret - anchor));
                        try { Clipboard.SetText(selected, TextDataFormat.UnicodeText); }
                        catch (ExternalException) { /* Clipboard busy. Retain selection for retry. */ }
                    }
                    break;
                case Keys.Home: case Keys.Control | Keys.Home: ScrollTo(0); break;
                case Keys.End: case Keys.Control | Keys.End: ScrollTo(maximum); break;
                case Keys.PageUp: ScrollTo(offset - page); break;
                case Keys.PageDown: ScrollTo(offset + page); break;
                case Keys.Up: ScrollTo(offset - leading); break;
                case Keys.Down: ScrollTo(offset + leading); break;
                default: base.OnKeyDown(e); return;
            }
            e.SuppressKeyPress = true;
            base.OnKeyDown(e);
        }

        sealed class TranscriptAccess : ControlAccessibleObject
        {
            readonly ClearTranscript transcript;
            internal TranscriptAccess(ClearTranscript control) : base(control) { transcript = control; }
            public override string Value { get { return transcript.Text; } set { } }
            public override string Description
            {
                get { return transcript.pending ? "正在思考。" + base.Description : base.Description; }
            }
            public override AccessibleStates State { get { return base.State | AccessibleStates.ReadOnly; } }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new TranscriptAccess(this);
        }

        void ReleaseEdges() {
            if(fadeTop != null)fadeTop.Dispose();
            if(fadeBottom != null)fadeBottom.Dispose();
            fadeTop = fadeBottom = null;
            lastSurface = null;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                field.Dispose();
                ReleaseEdges();
                if (body != null) body.Dispose();
                if (translation != null) translation.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
