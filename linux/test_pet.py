import cairo
from pet import COATS, draw, location

screen = (3072, 1728)
for size in (48, 96, 180):
    def position(x, y, left=0):
        return location((x, y, left, 0, 1536 - left, 864, 1536, 864, False, False), screen, size)

    assert position(0, 0) == (0, 0)
    assert position(1535, 863) == (3072 - size, 1728 - size)
    assert position(768, 432)[0] == 1536 - size // 2
    assert position(768, 432, 768)[0] == 1536
    for style, coat in COATS.items():
        frames = set()
        for mode in ('idle', 'walk', 'click', 'sleep', 'play'):
            image = cairo.ImageSurface(cairo.FORMAT_ARGB32, size, size)
            draw(cairo.Context(image), size, style, coat, 1, mode == 'walk', mode == 'click',
                 mode == 'sleep', mode == 'play')
            pixels = bytes(image.get_data())
            assert pixels[:4] == bytes(4) and any(pixels)
            frames.add(pixels)
        assert len(frames) == 5, style
