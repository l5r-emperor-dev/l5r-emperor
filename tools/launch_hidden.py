#!/usr/bin/env python3
"""Windows: run the built game without a command window (issue #1678).

`launch_hidden.py LOG COMMAND...` starts a windowless watcher and returns, so the build window can close. The watcher runs
the game, appends its output to LOG, and shows a message box if the game exits with an error, since no window is left to say so.
"""
import os
import subprocess
import sys
import time


def start(log, command):
    # Its own hidden console and no inherited handles: the build window and its `tee` can then end while the game runs.
    subprocess.Popen(
        [sys.executable, os.path.abspath(__file__), '--watch', log, *command],
        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
        close_fds=True, creationflags=subprocess.CREATE_NO_WINDOW)


def name_window(game):
    # Issue #1680: the taskbar should treat the game as the launcher, not as the Godot editor. Cosmetic, so a failure only goes to the log.
    import windows_taskbar
    for _ in range(300):
        windows = windows_taskbar.windows_of(game.pid)
        if windows:
            for window in windows:
                windows_taskbar.identify_window(window)
            return
        if game.poll() is not None:
            return
        time.sleep(0.1)


def watch(log, command):
    with open(log, 'ab') as output:
        try:
            game = subprocess.Popen(command, stdin=subprocess.DEVNULL, stdout=output, stderr=subprocess.STDOUT)
            try:
                name_window(game)
            except Exception as error:
                output.write(f'Taskbar name not set: {error}\n'.encode('utf-8'))
            code = game.wait()
            problem = f'L5R Emperor exited with an error (code {code}).' if code else ''
        except OSError as error:
            code, problem = 1, f'L5R Emperor could not start: {error}'
        if problem:
            output.write((problem + '\n').encode('utf-8'))
    if problem:
        import ctypes
        ctypes.windll.user32.MessageBoxW(None, f'{problem}\n\nSee {log}', 'L5R Emperor', 0x10 | 0x10000)
    return code


if __name__ == '__main__':
    if sys.platform != 'win32':
        sys.exit('launch_hidden.py is only for Windows.')
    if sys.argv[1:2] == ['--watch'] and len(sys.argv) > 3:
        sys.exit(watch(sys.argv[2], sys.argv[3:]))
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    start(os.path.abspath(sys.argv[1]), sys.argv[2:])
