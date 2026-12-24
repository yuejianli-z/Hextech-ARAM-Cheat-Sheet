"""Premultiplied Win32 BGRA without loading a numerical runtime."""
import ctypes
from PIL import Image, ImageChops
from typing import NamedTuple


class LayerPixels(NamedTuple):
    size: tuple[int, int]
    bgra: bytes

def premultiplied_bgra(image):
    r,g,b,a=(image if image.mode=='RGBA' else image.convert('RGBA')).split()
    return Image.merge('RGBA', (ImageChops.multiply(b,a),ImageChops.multiply(g,a),
                                ImageChops.multiply(r,a),a)).tobytes()


def write_layer(bits, image, decorative=False):
    """Fill a top-down 32-bit DIB. The caller commits once after the last strip."""
    w,h=image.size
    if isinstance(image, LayerPixels):
        if len(image.bgra)!=w*h*4:
            raise ValueError('Unexpected layer byte count')
        ctypes.memmove(bits, image.bgra, len(image.bgra))
        return

    # Avoid holding a full-size copy of the four input planes, the multiplied
    # planes and a packed copy at once on wide banners and 4K loading screens.
    # Preserve the distinct alpha rounding of the two established renderers.
    step=max(1,131072//w)
    for y in range(0,h,step):
        strip=image if h<=step else image.crop((0,y,w,min(h,y+step)))
        if decorative:
            rgba=strip if strip.mode=='RGBA' else strip.convert('RGBA')
            data=rgba.convert('RGBa').tobytes('raw','BGRa')
        else:
            data=premultiplied_bgra(strip)
        ctypes.memmove(bits.value+y*w*4,data,len(data))
        del data
