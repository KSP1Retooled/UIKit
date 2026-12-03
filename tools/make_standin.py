"""Writes a 64x64 magenta rounded-rect PNG used as the editor stand-in for rect_round_color."""
import struct, sys, zlib

SIZE, RADIUS = 64, 6
out = sys.argv[1]

def inside(x, y):
    cx = min(max(x, RADIUS), SIZE - 1 - RADIUS)
    cy = min(max(y, RADIUS), SIZE - 1 - RADIUS)
    return (x - cx) ** 2 + (y - cy) ** 2 <= RADIUS ** 2

rows = []
for y in range(SIZE):
    row = bytearray([0])
    for x in range(SIZE):
        if not inside(x, y):
            row += bytes((0, 0, 0, 0))
            continue
        edge = not (inside(x - 2, y) and inside(x + 2, y) and inside(x, y - 2) and inside(x, y + 2))
        row += bytes((80, 0, 80, 255)) if edge else bytes((255, 0, 255, 255))
    rows.append(bytes(row))

def chunk(kind, data):
    body = kind + data
    return struct.pack('>I', len(data)) + body + struct.pack('>I', zlib.crc32(body) & 0xFFFFFFFF)

png = b'\x89PNG\r\n\x1a\n'
png += chunk(b'IHDR', struct.pack('>IIBBBBB', SIZE, SIZE, 8, 6, 0, 0, 0))
png += chunk(b'IDAT', zlib.compress(b''.join(rows), 9))
png += chunk(b'IEND', b'')
with open(out, 'wb') as fh:
    fh.write(png)
