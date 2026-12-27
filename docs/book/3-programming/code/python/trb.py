"""Reads a .TRB file of the TERN-1 and prints its trytes."""
import struct
import sys
import zlib


def read_trb(data):
    if len(data) < 16 or data[:4] != b"TRB1" or data[4] > 3 or data[5:8] != bytes(3):
        raise ValueError("this is no .TRB file")
    count, crc = struct.unpack("<II", data[8:16])
    packed = data[16:]
    if len(packed) != (9 * count + 4) // 5 or zlib.crc32(packed) != crc or any(b > 242 for b in packed):
        raise ValueError("the .TRB file is damaged")
    trits = []
    for byte in packed:
        for _ in range(5):
            trits.append(byte % 3 - 1)
            byte //= 3
    if any(trits[9 * count:]):
        raise ValueError("the .TRB file is damaged")
    return [sum(trit * 3**k for k, trit in enumerate(trits[i:i + 9])) for i in range(0, 9 * count, 9)]


if __name__ == "__main__":
    with open(sys.argv[1], "rb") as file:
        print(read_trb(file.read()))
