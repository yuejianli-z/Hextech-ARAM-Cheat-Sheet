"""One sequential Windows OCR engine/event loop per calling thread.

The engine is the same Windows zh-Hans-CN component used by winocr. Reuse its
language model and explicitly release each bitmap; do not retain OCR images.
"""
import atexit
import asyncio
import threading

_local=threading.local()


def _bitmap(image):
    """Give Windows the same RGBA bytes without keeping two staging copies."""
    from winrt.windows.graphics.imaging import SoftwareBitmap,BitmapPixelFormat
    if image.mode in ('RGB','RGBA'):
        pixels = image.tobytes('raw','RGBA')
    else:
        pixels = image.convert('RGBA').tobytes()
    try:
        # The bundled PyWinRT accepts a readable buffer. Windows owns its copy
        # once this returns, so the bytes can be freed before OCR starts.
        return SoftwareBitmap.create_copy_from_buffer(
            pixels,BitmapPixelFormat.RGBA8,image.width,image.height)
    except TypeError:
        # Compatibility for older projections requiring a WinRT IBuffer.
        from winrt.windows.storage.streams import DataWriter
        writer=DataWriter()
        try:
            writer.write_bytes(pixels)
            return SoftwareBitmap.create_copy_from_buffer(
                writer.detach_buffer(),BitmapPixelFormat.RGBA8,image.width,image.height)
        finally:
            writer.close()


class WindowsOCR:
    def __init__(self):
        from winrt.windows.media.ocr import OcrEngine
        from winrt.windows.globalization import Language
        self.engine=OcrEngine.try_create_from_language(Language('zh-Hans-CN'))
        if self.engine is None:raise RuntimeError('Windows 简体中文 OCR 尚未安装')
        self.runner=asyncio.Runner()
        atexit.register(self.close)

    async def _recognize(self,image):
        bitmap = _bitmap(image)
        try:return await self.engine.recognize_async(bitmap)
        finally:bitmap.close()

    def recognize(self,image):
        return self.runner.run(self._recognize(image))

    def close(self):
        self.runner.close()


def recognize(image):
    reader=getattr(_local,'reader',None)
    if reader is None:
        reader=_local.reader=WindowsOCR()
    return reader.recognize(image)


def warm_up():
    """Load WinRT and exercise the calling thread's engine on synthetic text."""
    if getattr(_local, 'reader', None) is not None:
        return
    from PIL import Image, ImageDraw
    with Image.new('RGB', (192, 48), 'black') as sample:
        ImageDraw.Draw(sample).text((8, 6), '123 456 789', fill='white', font_size=24)
        reader = WindowsOCR()
        try:
            reader.recognize(sample)
        except Exception:
            # Let the first real read try a new engine after a failed warmup.
            atexit.unregister(reader.close)
            reader.close()
            raise
        _local.reader = reader
