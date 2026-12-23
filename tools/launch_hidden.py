#!/usr/bin/env python3
"""Windows: run the built game without a command window (issue #1678).

`launch_hidden.py LOG COMMAND...` starts a windowless watcher and returns, so the build window can close. The watcher runs
the game, appends its output to LOG, and shows a message box if the game exits with an error, since no window is left to say so.
"""
import os
import subprocess
import sys


def start(log, command):
    # Its own hidden console and no inherited handles: the build window and its `tee` can then end while the game runs.
    subprocess.Popen(
        [sys.executable, os.path.abspath(__file__), '--watch', log, *command],
        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
        close_fds=True, creationflags=subprocess.CREATE_NO_WINDOW)


def watch(log, command):
    with open(log, 'ab') as output:
        try:
            code = subprocess.call(command, stdin=subprocess.DEVNULL, stdout=output, stderr=subprocess.STDOUT)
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
