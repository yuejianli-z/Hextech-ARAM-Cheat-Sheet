"""Native page navigation for a multi-page champion bench only."""
import ctypes


class PageHotkey:
    def __init__(self, direction, register=None, unregister=None):
        if direction not in (-1, 1):
            raise ValueError("Page direction must be -1 or 1")
        self.hotkey_id, self.vk = (0x4859, ord("J")) if direction == -1 else (0x485A, ord("L"))
        self.modifiers = 0x4000 | 0x0002 | 0x0001  # No repeat, Ctrl + Alt
        if register is None or unregister is None:
            user = ctypes.WinDLL('user32', use_last_error=True)
            user.RegisterHotKey.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_uint, ctypes.c_uint]
            user.RegisterHotKey.restype = ctypes.c_int
            user.UnregisterHotKey.argtypes = [ctypes.c_void_p, ctypes.c_int]
            user.UnregisterHotKey.restype = ctypes.c_int
            register, unregister = user.RegisterHotKey, user.UnregisterHotKey
        self.register = register
        self.unregister = unregister
        self.hwnd = None
        self.registered = False
        self.failed = False

    def sync(self, active, hwnd=None):
        if not active:
            self.close()
            self.failed = False
            return False
        if self.registered and self.hwnd == hwnd:
            return True
        if self.failed or not hwnd:
            return False
        self.close()
        self.hwnd = hwnd
        self.registered = bool(self.register(hwnd, self.hotkey_id, self.modifiers, self.vk))
        self.failed = not self.registered
        return self.registered

    def close(self):
        if self.registered:
            self.unregister(self.hwnd, self.hotkey_id)
        self.hwnd = None
        self.registered = False
