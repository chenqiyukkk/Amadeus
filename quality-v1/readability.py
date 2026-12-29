"""Read only source declarations. No product execution, images, display APIs or messages."""
import hashlib
import itertools
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]
WHITE, BLACK = (255, 255, 255), (0, 0, 0)
RGB = r'Color\.FromArgb\((\d+),(\d+),(\d+)\)'
TEXT, GRAPHIC = 4.5, 3.0


def source(name):
    path = ROOT / 'desktop' / (name + '.cs')
    if path.resolve() != path or path.stat().st_nlink != 1 or path.stat().st_size > 256 * 1024:
        raise ValueError('invalid source')
    data = path.read_bytes()
    print('SOURCE', name, hashlib.sha256(data).hexdigest()[:12])
    return re.sub(r'\s+', '', data.decode('utf-8-sig'))


def require(code, *markers):
    if any(marker not in code for marker in markers):
        raise ValueError('review changed rendering branch')


def capture(code, prefix, pattern):
    hits = list(re.finditer(re.escape(prefix) + pattern, code))
    if len(hits) != 1:
        raise ValueError('review color marker ' + prefix[:42])
    return tuple(map(int, hits[0].groups()))


def color(code, prefix):
    return capture(code, prefix, RGB)


def pair(code, prefix):
    colors = capture(code, prefix, RGB + ':' + RGB)
    return colors[:3], colors[3:]


def luminance(rgb):
    def linear(v):
        s = v / 255.0
        return s / 12.92 if s <= .04045 else ((s + .055) / 1.055) ** 2.4
    return sum(weight * linear(value) for weight, value in zip((.2126, .7152, .0722), rgb))


def contrast(ink, bg):
    a, b = luminance(ink), luminance(bg)
    return (max(a, b) + .05) / (min(a, b) + .05)


def mix(a, b, weight):
    # GlassSurface.Mix, also used as a model for source-over on opaque colors.
    return tuple((x * (255 - weight) + y * weight + 127) // 255 for x, y in zip(a, b))


def blend(a, b, weight):
    # GlassSurface.Blend uses 256 steps, unlike Mix.
    return tuple((x * (256 - weight) + y * weight) // 256 for x, y in zip(a, b))


def hexrgb(rgb):
    return '#%02X%02X%02X' % rgb


def fixed(name, values, target=TEXT):
    fail = min(values) < target
    print('ISSUE' if fail else 'PASS', name, ' / '.join('%.2f:1' % v for v in values))
    return int(fail)


def buttons(settings, chat):
    require(settings, 'primary=!tab&&button.Primary&&button.Enabled',
            'danger=id=="confirm"&&Confirming=="delete"', 'if(down)box.Inflate(',
            'newLinearGradientBrush(box,a,z,85f)', 'g.FillPath(wash,path)',
            '!button.Enabled?ink:primary?Color.White:', 'TextRenderer.DrawText(g,button.Text,button.Font,box,foreground,',
            'if(contrast)a=z=primary?SystemColors.Highlight:SystemColors.Window;',
            'contrast?(primary?SystemColors.HighlightText:SystemColors.WindowText)')
    require(chat, 'SendButton.Text=pending?"取消":stopping?"打断":"发送";',
            'send?(b.Text=="发送"?"send":"stop")', 'elseif(recording||name=="stop")',
            'if(b.Enabled&&hot&&!HighContrast)fill=GlassSurface.Mix(fill,reverse?Color.White:Color.Black,',
            'ink=HighContrast?SystemColors.HighlightText:!b.Enabled?ink:reverse?', 'g.FillPath(brush,path)')
    starts = pair(settings, 'vara=primary?(danger?')
    ends = pair(settings, 'varz=primary?(danger?')
    hots = pair(settings, 'if(hot&&primary)z=danger?')
    issues = 0
    for index, role in enumerate(('delete-confirm', 'primary')):
        for state, end in (('idle', ends[index]), ('hover+pressed', hots[index])):
            start = starts[index]
            mid = tuple(round((a + b) / 2) for a, b in zip(start, end))
            issues += fixed('DesktopSettings %s %s white on %s..%s start/mid/end' %
                            (role, state, hexrgb(start), hexrgb(end)),
                            [contrast(WHITE, c) for c in (start, mid, end)])
    send = pair(chat, 'b.Text=="发送"?(reverse?')
    stop = pair(chat, color_expr(send[1]) + '):(reverse?')
    dark = color(chat, 'ink=HighContrast?SystemColors.HighlightText:!b.Enabled?ink:reverse?')
    require(chat, 'ink=HighContrast?SystemColors.HighlightText:!b.Enabled?ink:reverse?' + color_expr(dark) + ':Color.White;')
    pressed, hover = capture(chat, 'GlassSurface.Mix(fill,reverse?Color.White:Color.Black,down?', r'(\d+):(\d+)\)')
    for index, field in enumerate(('dark-editor', 'light-editor')):
        ink, shade = (dark, WHITE) if index == 0 else (WHITE, BLACK)
        for role, colors, target in (('send-icon', send, GRAPHIC), ('stop-text', stop, TEXT)):
            base = colors[index]
            issues += fixed('ClearChat %s %s %s on %s idle/hover/pressed' %
                            (role, field, hexrgb(ink), hexrgb(base)),
                            [contrast(ink, mix(base, shade, a)) for a in (0, hover, pressed)], target)
    return issues


def color_expr(rgb):
    return 'Color.FromArgb(%d,%d,%d)' % rgb


def fields(settings, chat, glass):
    """Explore flat synthetic textures plus one mixed row. No pixels are loaded."""
    require(glass, 'GlassStyle.Contrast:GlassStyle.Clear', 'classGlassSurface',
            '(a.R*j+b.R*k+127)/255', 'intw=256-weight;', 'Style==GlassStyle.Clear?ClearWash:FrostWash',
            'booldark=(lo+.05)/.055>=1.05/(hi+.05);', 'if(g!=null&&ratio<4.85)',
            'if(Ratio(muted,lo,hi,dark)>=4.85)ink=muted;', 'if(ratio<4.85){ink=',
            'while(alpha<180&&ContrastRatio(Mix(c,dark?Color.White:Color.Black,alpha),ink)<4.85)alpha+=6;',
            'dark=total/Math.Max(1,n)>.18;', 'if(worst>=4.95)', 'if(Ratio(secondary,lo,hi,dark)<4.95)secondary=ink;',
            'doubletarget=dark?.23+.16*value:.102+.045*value;', 'returnBlend(c,towards,hi);',
            'secondary=ink;layer=newBitmap(', 'ink=secondary=SystemColors.WindowText;return;',
            'if(Style==GlassStyle.Contrast){', 'returnSystemColors.WindowText;',
            'Style==GlassStyle.Contrast?SystemColors.Window.ToArgb():')
    require(chat, 'field.Apply(g,source,Bounds,visibleRows);', 'field.Foreground(r.Japanese)',
            'boollight=GlassSurface.Luminance(editColor)>.185;',
            'editInk=HighContrast?SystemColors.WindowText:GlassSurface.Luminance(editColor)>.185?',
            'Draft.ForeColor=editInk;', 'placeholder.BackColor=Draft.BackColor=editColor;',
            'placeholder.ForeColor=GlassSurface.ContrastRatio(hint,editColor)>4.55?hint:editInk;',
            'editColor=HighContrast?SystemColors.Window:surface.Average(input);',
            'fill=HighContrast?(b.Enabled?SystemColors.Highlight:SystemColors.Window)',
            'if(this==owner.Voice||this==owner.SendButton)e.Graphics.Clear(owner.editColor);',
            'Colorink=send||recording?editInk:Ink(b.Bounds,false);', 'if(send||hot||focus)',
            'b.Enabled||HighContrast?ink:GlassSurface.Mix(editInk,editColor,',
            'Colorink=ReadInk(g,origin,run,quiet);')
    require(settings, 'booldark=ClearUI.GlassSurface.Luminance(field)<.185;',
            'Sheet.ReadInk(null,Point.Empty,button.Bounds,!button.Enabled)',
            'surface.ReadInk(g,Point.Empty,run,color==soft);', 'id=="delete"?(reverse?',
            '):ruby):hot?accent:ink;', 'if(!button.Plain||hot||focus||id=="close")',
            'g.FillPath(shade,path)', 'Color.FromArgb(tab||hot?', 'KeyBox=newTextBox',
            'BackColor=contrast?SystemColors.Window:ClearUI.GlassSurface.Mix(field,',
            'GlassTile(g,R(195,68,426,282),paper)', 'Add("delete","删除",310,290,66,37,false,',
            'Add("test","测试连接",382,290,94,37,false,', 'BackColor=Color.Transparent;')
    fallback = color(glass, 'intflat=Style==GlassStyle.Contrast?SystemColors.Window.ToArgb():')
    wash, = capture(glass, 'constintClearWash=', r'(\d+),')
    tint = re.search(r'colors\[pos\]=Blend\(c,0x([0-9a-fA-F]{6}),gain\)', glass)
    if not tint:
        raise ValueError('review glass wash')
    tint = tuple(bytes.fromhex(tint[1]))
    text = pair(glass, 'Colorink=dark?')
    muted = pair(glass, 'Colormuted=dark?')
    strong = color(glass, 'if(ratio<4.85){ink=dark?'), WHITE
    body = pair(glass, 'dark=total/Math.Max(1,n)>.18;ink=dark?')
    translation = pair(glass, 'secondary=dark?')
    edit_tint = color(chat, 'Mix(editColor,light?Color.White:')
    edit_weights = capture(chat, color_expr(edit_tint) + ',light?', r'(\d+):(\d+)\)')
    edit_dark = color(chat, 'GlassSurface.Luminance(editColor)>.185?')
    hint_weight, = capture(chat, 'varhint=GlassSurface.Mix(editInk,editColor,', r'(\d+)\)')
    disabled_weight, = capture(chat, 'b.Enabled||HighContrast?ink:GlassSurface.Mix(editInk,editColor,', r'(\d+)\)')
    down, over, focus = capture(chat, 'Colorfill=Color.FromArgb(down?', r'(\d+):hot\?(\d+):(\d+),ink\)')
    key_tint = color(settings, 'Mix(field,dark?')
    key_weights = capture(settings, color_expr(key_tint) + ':Color.White,dark?', r'(\d+):(\d+)\)')
    key_dark = color(settings, 'ForeColor=contrast?SystemColors.WindowText:dark?Color.White:')
    accent = color(settings, 'blue='), color(settings, 'Coloraccent=reverse?')
    danger = color(settings, 'ruby='), color(settings, 'id=="delete"?(reverse?')
    plain = WHITE, color(settings, 'varbaseColor=reverse?')
    pa, *paper = capture(settings, 'Colorpaper=Color.FromArgb(', r'(\d+),(\d+),(\d+),(\d+)\)')
    sa, *shadow = capture(settings, 'varshade=newSolidBrush(Color.FromArgb(', r'(\d+),(\d+),(\d+),(\d+)\)')
    endpoints = re.findall(r'Color\.FromArgb\(tab\|\|hot\?(\d+):(\d+),baseColor\)', settings)
    if len(endpoints) != 2:
        raise ValueError('review secondary gradient')
    hot_a, normal_a = (round(sum(map(int, col)) / 2) for col in zip(*endpoints))

    def read_ink(bg, quiet=False, protect=True):
        y = luminance(bg)
        index = int((y + .05) / .055 < 1.05 / (y + .05))
        ink = muted[index] if quiet and contrast(muted[index], bg) >= 4.85 else text[index]
        if contrast(ink, bg) < 4.85:
            ink = strong[index]
        if protect:
            shade = (WHITE, BLACK)[index]
            for weight in range(0, 181, 6):
                backing = mix(bg, shade, weight)
                if contrast(ink, backing) >= 4.85:
                    break
            return contrast(ink, backing)
        return index, ink

    def transcript(row):
        light = sum(map(luminance, row)) / len(row) > .18
        ink, alt = body[not light], translation[not light]
        def worst(fg, colors):
            return min(contrast(fg, bg) for bg in colors)
        # The production ratio is directional, even on a mixed row.
        extreme = (min if light else max)(map(luminance, row))
        def directional(fg):
            ratio = (extreme + .05) / (luminance(fg) + .05)
            return ratio if light else 1 / ratio
        if directional(ink) >= 4.95:
            return worst(ink, row), worst(alt if directional(alt) >= 4.95 else ink, row)
        def prepare(c):
            target = .23 + .16 * luminance(c) if light else .102 + .045 * luminance(c)
            lo, hi = 0, 256
            toward = WHITE if light else BLACK
            def enough(v):
                return v >= target if light else v <= target
            if enough(luminance(c)):
                return c
            while lo + 1 < hi:
                mid = (lo + hi) // 2
                if enough(luminance(blend(c, toward, mid))):
                    hi = mid
                else:
                    lo = mid
            return blend(c, toward, hi)
        return (worst(ink, map(prepare, row)),) * 2

    def sample(bg):
        dark = luminance(bg) <= .185
        edit = mix(bg, edit_tint if dark else WHITE, edit_weights[dark])
        ink = edit_dark if luminance(edit) > .185 else WHITE
        hint = mix(ink, edit, hint_weight)
        hint = hint if contrast(hint, edit) > 4.55 else ink
        key_light = luminance(bg) >= .185
        key = mix(bg, WHITE if key_light else key_tint, key_weights[key_light])
        main, ja = transcript([bg])
        index, unprotected = read_ink(bg, protect=False)
        # Page 0 places transparent Test and Delete buttons over a paper tile.
        # ReadInk samples the original Sheet, not the tile or button wash.
        shade = mix(mix(bg, paper, pa), shadow, sa)
        idle, hot = (mix(shade, plain[index], weight) for weight in (normal_a, hot_a))
        return {
            'Glass.ReadInk': read_ink(bg), 'Glass.secondary': read_ink(bg, True),
            'ClearChat.body': main, 'ClearChat.translation': ja, 'ClearChat.draft': contrast(ink, edit),
            'ClearChat.placeholder': contrast(hint, edit), 'DesktopSettings.key': contrast(key_dark if key_light else WHITE, key),
            'ClearChat.voice-idle': contrast(ink, edit), 'ClearChat.voice-focus': contrast(ink, mix(edit, ink, focus)),
            'ClearChat.voice-hover': contrast(ink, mix(edit, ink, over)), 'ClearChat.voice-pressed': contrast(ink, mix(edit, ink, down)),
            'ClearChat.voice-disabled': contrast(mix(ink, edit, disabled_weight), edit),
            'DesktopSettings.test-idle': contrast(unprotected, idle),
            'DesktopSettings.test-hover+pressed': contrast(accent[index], hot),
            'DesktopSettings.delete-idle': contrast(danger[index], idle),
            'DesktopSettings.delete-hover+pressed': contrast(danger[index], hot),
        }

    # Unmeasured wallpaper and alpha overlays are stress observations, not release failures.
    textures = [(i, i, i) for i in range(256)] + list(itertools.product((0, 128, 255), repeat=3))
    backgrounds = [blend(c, tint, wash) for c in textures]
    results = [sample(c) for c in backgrounds]
    issues = 0
    print('MODEL no-texture fallback', hexrgb(fallback), 'and 256 gray + 27 RGB flat textures, ClearWash', wash)
    for name, base in sample(fallback).items():
        value, index = min((row[name], i) for i, row in enumerate(results))
        neutral, level = min((row[name], i) for i, row in enumerate(results[:256]))
        disabled = name.endswith('disabled')
        deterministic = name in ('ClearChat.draft', 'ClearChat.placeholder', 'DesktopSettings.key')
        fail = deterministic and base < TEXT
        issues += fail
        label = 'ISSUE' if fail else 'EXEMPT' if disabled else 'OBSERVED' if min(base, value) < TEXT else 'MODEL'
        detail = (' neutral %s -> %.2f:1' % (hexrgb(textures[level]), neutral)) if label == 'OBSERVED' else ''
        print(label, name, 'fallback %.2f:1; synthetic min %.2f:1' % (base, value),
              'texture', hexrgb(textures[index]), 'surface', hexrgb(backgrounds[index]) + detail)
    print('MODEL ReadingField mixed black/white full correction %.2f:1' %
          transcript([backgrounds[0], backgrounds[255]])[0])
    print('SOURCE high contrast uses system Window/WindowText and Highlight/HighlightText; placeholder may blend.')
    print('UNVERIFIED system high contrast colors, actual backdrops, glyph positions, transitions, edge and alpha composition')
    return issues


if __name__ == '__main__':
    try:
        settings, chat, glass = map(source, ('DesktopSettings', 'NativeChat', 'DesktopGlass'))
        findings = buttons(settings, chat) + fields(settings, chat, glass)
        print('Nominal sRGB. Proposed text 4.5:1, icons 3:1. OBSERVED = synthetic risk, not a measured failure.')
        sys.exit(int('--strict' in sys.argv and findings > 0))
    except (ValueError, OSError) as error:
        print('REVIEW: source color definitions changed', str(error) if type(error) is ValueError else '')
        sys.exit(2)
