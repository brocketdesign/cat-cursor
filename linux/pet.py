from math import pi, sin

COATS = {'midnight': '#303042', 'marmalade': '#f19438', 'tuxedo': '#34343d',
         'calico': '#ffebcd', 'siamese': '#e6cbab', 'smoke': '#949eae',
         'fox': '#ed773c', 'bunny': '#fff3e6', 'bear': '#a77049', 'puppy': '#c48a57'}


def location(sample, screen, size):
    x, y, left, top, width, height, sw, sh, _, _ = sample
    # Mutter reports logical coordinates. XWayland can expose a larger root.
    sx, sy = screen[0] / sw, screen[1] / sh
    x = min(max(left * sx, x * sx - size / 2), (left + width) * sx - size)
    y = min(max(top * sy, y * sy - size * .84), (top + height) * sy - size)
    return round(x), round(y)


def draw(cr, size, style, coat, time, moving, pressed, sleeping, yarn):
    cr.scale(size / 120, size / 120)
    ink, cream, pink = '#242032', '#fff9ed', '#ff849b'

    def paint(color):
        cr.set_source_rgb(*(int(color[i:i+2], 16) / 255 for i in (1, 3, 5)))

    def finish(color, border):
        if border:
            cr.set_line_width(3)
            paint(border)
            cr.stroke_preserve()
        paint(color)
        cr.fill()

    def oval(x, y, rx, ry, color, border=None):
        cr.save()
        cr.translate(x, y)
        cr.scale(rx, ry)
        cr.arc(0, 0, 1, 0, 2 * pi)
        cr.restore()
        finish(color, border)

    def ear(x, sign):
        cr.move_to(x - 14, 44)
        cr.line_to(x + sign * 9, 12)
        cr.line_to(x + 14, 44)
        finish(coat, cream)
        oval(x + sign * 5, 31, 5, 9, pink)

    stride = sin(time * 17) if moving else 0
    sway = sin(time * 3)
    cr.set_line_join(1)
    cr.set_line_cap(1)
    cr.move_to(75, 86)
    cr.curve_to(112, 94, 93 + sway * 6, 48, 106, 43 + 6 * sway)
    for width, color in [(15, cream), (11, coat)]:
        paint(color)
        cr.set_line_width(width)
        cr.stroke_preserve()
    cr.new_path()
    oval(58, 80, 27, 24, coat, cream)
    oval(58, 83, 16, 17, cream)
    for side in (-1, 1):
        lift = 15 if side == 1 and (pressed or yarn) else side * stride * 6
        oval(58 + side * 14, 98 - lift, 10, 8, coat, cream)
    if yarn:
        oval(89 + sway * 10, 99, 12, 12, pink, cream)
        oval(89 + sway * 10, 99, 6, 10, pink, '#ce4268')
    cr.translate(0, 12 if sleeping else 2 * abs(stride) + sway)
    for side in (-1, 1):
        x = 56 + 22 * side
        if style == 'bunny':
            oval(x, 25, 10, 20, coat, cream)
            oval(x, 25, 5, 14, pink)
        elif style == 'bear':
            oval(x, 31, 13, 13, coat, cream)
        elif style != 'puppy':
            ear(x, side)
    oval(56, 52, 34, 27, coat, cream)
    if style in ('marmalade', 'smoke'):
        for x in (48, 56, 64):
            oval(x, 33, 2, 6, '#995229' if style == 'marmalade' else '#555568')
    elif style == 'calico':
        oval(40, 43, 13, 11, '#ed853a')
        oval(69, 41, 12, 11, ink)
    elif style == 'siamese':
        oval(56, 55, 25, 20, '#674741')
    elif style == 'puppy':
        for x in (24, 88):
            oval(x, 46, 10, 19, '#885031', cream)
    if style in ('tuxedo', 'fox', 'bear', 'puppy'):
        oval(56, 65, 17, 12, cream)
    for x in (42, 70):
        if sleeping or time % 5 < .13:
            oval(x, 53, 7, 1.6, ink, cream)
        else:
            oval(x, 52, 8, 9, '#ffce64')
            oval(x, 52, 6, 7, ink)
            oval(x - 2, 49, 2, 2, cream)
    oval(56, 61, 4, 3, pink)
    if pressed:
        oval(56, 69, 4, 4, ink)
