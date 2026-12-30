#!/usr/bin/env python3
"""Show what a server says of itself at /health (src/L5R.Core/ServerReport.cs), and optionally check which commit it runs."""
import argparse
import datetime
import json
import struct
import urllib.request


def read(data: bytes) -> dict:
    if len(data) < 70 or data[:4] != b'L5R\x01' or len(data) < 70 + data[69]:
        raise ValueError('That is not a server report of this game (online version 7 or later).')
    protocol, oldest = struct.unpack('>ii', data[4:12])
    day = struct.unpack('>i', data[65:69])[0]
    return {'online version': protocol, 'oldest accepted': oldest, 'content': data[70:70 + data[69]].decode('ascii'), 'referee': data[12:44].hex(),
            'commit': data[44:64].hex() if any(data[44:64]) else None, 'local changes': {1: False, 2: True}.get(data[64]), 'built': datetime.date.fromordinal(day + 1).isoformat() if day else None}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('server', help='for example http://127.0.0.1:5210')
    parser.add_argument('--commit', help='fail unless the server runs this commit')
    arguments = parser.parse_args()
    with urllib.request.urlopen(arguments.server.rstrip('/') + '/health', timeout=10) as answer:
        report = read(answer.read())
    print(json.dumps(report, indent=2))
    if arguments.commit and report['commit'] != arguments.commit:
        raise SystemExit(f'The server runs {report["commit"]}, not {arguments.commit}.')
