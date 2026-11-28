# Writes the icon's SVGs: imostra.svg (256 px) and a drawing per small size (imostra-16.svg ...): a painting in its
# frame, an abstract figure on the canvas (a head, a leaning body, one arm reaching up to the sun) before a hill. The
# frame and the canvas have every edge on a whole pixel of that size, so the small icons are sharp; the smallest sizes
# leave out the arms and the sun. Then make-ico.ps1 makes imostra.ico and imostra.png:
#   python fit-sizes.py
#   .\make-ico.ps1

FRAME = '#b9802c'      # the frame: warm gold
FRAME_IN = '#7a4f17'   # the frame's inner edge
CANVAS = '#f6efdc'     # the canvas
HILL = '#9cc9b4'       # the hill behind the figure
SUN = '#f2bf4a'        # the sun
HEAD = '#e04f47'       # the figure's head
BODY = '#2f4fa8'       # its body
ARM = '#1f2a3a'        # its arms: brush strokes
SMALL = [16, 20, 24, 32, 40, 48, 64]


def svg(s):
    k = s / 256
    r = lambda v: int(v * k + 0.5)
    f = lambda v: round(v * k, 2)
    # The frame and the canvas, on whole pixels; the frame at least 2 px, its inner edge at least 1 px.
    out_l, out_t, out_r, out_b = r(16), r(28), s - r(16), s - r(28)
    border = max(2, r(22))
    edge = max(1, r(6))
    in_l, in_t, in_r, in_b = out_l + border, out_t + border, out_r - border, out_b - border
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {s} {s}">',
             f'<rect x="{out_l}" y="{out_t}" width="{out_r - out_l}" height="{out_b - out_t}" rx="{max(1, r(18))}" fill="{FRAME}"/>',
             f'<rect x="{in_l - edge}" y="{in_t - edge}" width="{in_r - in_l + 2 * edge}" height="{in_b - in_t + 2 * edge}" fill="{FRAME_IN}"/>',
             f'<rect x="{in_l}" y="{in_t}" width="{in_r - in_l}" height="{in_b - in_t}" fill="{CANVAS}"/>',
             f'<clipPath id="c"><rect x="{in_l}" y="{in_t}" width="{in_r - in_l}" height="{in_b - in_t}"/></clipPath>',
             '<g clip-path="url(#c)">',
             f'<circle cx="{f(60)}" cy="{f(236)}" r="{f(84)}" fill="{HILL}"/>']
    if s >= 32:
        parts.append(f'<circle cx="{f(80)}" cy="{f(80)}" r="{f(14)}" fill="{SUN}"/>')
    # The body: a leaning drop, wide at the shoulders, standing on the canvas's lower edge.
    parts.append(f'<path d="M{f(148)} {f(116)} C{f(178)} {f(118)} {f(182)} {f(158)} {f(168)} {f(204)} '
                 f'L{f(120)} {f(204)} C{f(128)} {f(166)} {f(120)} {f(120)} {f(148)} {f(116)} Z" fill="{BODY}"/>')
    if s >= 24:
        w = max(1.5, f(11))
        stroke = f'fill="none" stroke="{ARM}" stroke-width="{w}" stroke-linecap="round"'
        # One arm reaching up to the sun, the other swung out low.
        parts.append(f'<path d="M{f(138)} {f(128)} Q{f(116)} {f(118)} {f(100)} {f(94)}" {stroke}/>')
        parts.append(f'<path d="M{f(172)} {f(130)} Q{f(188)} {f(140)} {f(194)} {f(162)}" {stroke}/>')
    parts.append(f'<circle cx="{f(156)}" cy="{f(94)}" r="{max(1.5, f(18))}" fill="{HEAD}"/>')
    parts.append('</g></svg>\n')
    return ''.join(parts)


open('imostra.svg', 'w', newline='\n').write(svg(256))
for s in SMALL:
    open(f'imostra-{s}.svg', 'w', newline='\n').write(svg(s))
