#!/usr/bin/env python3
"""Windows Start menu shortcut and taskbar identity for the development launcher (issue #1680).

Windows lets only the player pin to the taskbar, so nothing here pins. The Start menu shortcut can be pinned, and the running
game's window names the launcher as its app: pinning that window pins the launcher rather than the Godot editor running it.
"""
import ctypes
import os
from pathlib import Path
import subprocess
import uuid

ROOT = Path(__file__).resolve().parents[1]
NAME = 'L5R Emperor - Latest'
APP_ID = 'L5REmperor.Development'
# The client's icon.svg as a Windows icon.
ICON = ROOT / 'tools' / 'windows' / 'l5r-emperor.ico'
LAUNCHER = ROOT / 'Play Latest.bat'
APP_USER_MODEL = '9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3'
RELAUNCH_COMMAND, RELAUNCH_ICON, RELAUNCH_NAME, APP_USER_MODEL_ID = 2, 3, 4, 5


def command():
    """The program and arguments that start the launcher. Windows pins programs, not batch files, so cmd.exe is the program."""
    return os.path.join(os.environ.get('SystemRoot', r'C:\Windows'), 'System32', 'cmd.exe'), f'/c ""{LAUNCHER}""'


def start_menu_shortcut():
    return Path(os.environ['APPDATA']) / 'Microsoft' / 'Windows' / 'Start Menu' / 'Programs' / f'{NAME}.lnk'


class Guid(ctypes.Structure):
    _fields_ = [('bytes', ctypes.c_ubyte * 16)]

    def __init__(self, text):
        super().__init__((ctypes.c_ubyte * 16)(*uuid.UUID(text).bytes_le))


class PropertyKey(ctypes.Structure):
    _fields_ = [('format', Guid), ('id', ctypes.c_ulong)]


class PropVariant(ctypes.Structure):
    _fields_ = [('type', ctypes.c_ushort), ('reserved', ctypes.c_ushort * 3), ('text', ctypes.c_wchar_p), ('unused', ctypes.c_void_p)]


def set_properties(open_store, values):
    """Write text properties to the IPropertyStore that open_store(interface id, out pointer) opens."""
    ctypes.OleDLL('ole32').CoInitialize(None)
    store = ctypes.c_void_p()
    open_store(ctypes.byref(Guid('886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99')), ctypes.byref(store))
    table = ctypes.cast(store, ctypes.POINTER(ctypes.POINTER(ctypes.c_void_p))).contents
    release = ctypes.WINFUNCTYPE(ctypes.c_ulong, ctypes.c_void_p)(table[2])
    set_value = ctypes.WINFUNCTYPE(ctypes.HRESULT, ctypes.c_void_p, ctypes.POINTER(PropertyKey), ctypes.POINTER(PropVariant))(table[6])
    commit = ctypes.WINFUNCTYPE(ctypes.HRESULT, ctypes.c_void_p)(table[7])
    try:
        for key, value in values:
            set_value(store, PropertyKey(Guid(APP_USER_MODEL), key), PropVariant(31, text=value))  # 31: VT_LPWSTR
        commit(store)
    finally:
        release(store)


def install_shortcut():
    shortcut = start_menu_shortcut()
    program, arguments = command()

    def literal(value):
        return "'" + str(value).replace("'", "''") + "'"

    subprocess.run(['powershell', '-NoProfile', '-NonInteractive', '-Command',
        f'$s = (New-Object -ComObject WScript.Shell).CreateShortcut({literal(shortcut)}); $s.TargetPath = {literal(program)}; '
        f'$s.Arguments = {literal(arguments)}; $s.WorkingDirectory = {literal(ROOT)}; $s.IconLocation = {literal(f"{ICON},0")}; '
        "$s.Description = 'Build and launch the current L5R Emperor checkout'; $s.Save()"], check=True)
    set_properties(lambda interface, store: ctypes.OleDLL('shell32').SHGetPropertyStoreFromParsingName(
        ctypes.c_wchar_p(str(shortcut)), None, 2, interface, store), [(APP_USER_MODEL_ID, APP_ID)])  # 2: GPS_READWRITE
    return shortcut


def windows_of(process_id):
    """The visible top-level windows of a process."""
    user32 = ctypes.WinDLL('user32')
    found = []

    @ctypes.WINFUNCTYPE(ctypes.c_int, ctypes.c_void_p, ctypes.c_void_p)
    def visit(window, _):
        owner = ctypes.c_ulong()
        user32.GetWindowThreadProcessId(ctypes.c_void_p(window), ctypes.byref(owner))
        if owner.value == process_id and user32.IsWindowVisible(ctypes.c_void_p(window)):
            found.append(window)
        return 1

    user32.EnumWindows(visit, None)
    return found


def identify_window(window):
    program, arguments = command()
    set_properties(lambda interface, store: ctypes.OleDLL('shell32').SHGetPropertyStoreForWindow(ctypes.c_void_p(window), interface, store), [
        (RELAUNCH_COMMAND, f'"{program}" {arguments}'), (RELAUNCH_NAME, NAME), (RELAUNCH_ICON, f'{ICON},0'), (APP_USER_MODEL_ID, APP_ID)])
