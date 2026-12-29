#!/usr/bin/env python3
"""Prints the report inside an encrypted USB-Helper file (ReportSeal.cs), for the maintainer.

Usage: open-report.py FILE KEYFILE   (KEYFILE holds the base64 key, kept in the private keygen repository)
Needs: pip install cryptography
"""
import base64, gzip, json, sys

from cryptography.hazmat.primitives.ciphers.aead import AESGCM

FORMAT = "usb-helper-encrypted"


def main(path, key_path):
    with open(path, encoding="utf-8-sig") as file:
        sealed = json.load(file)
    if sealed.get("encryption") != FORMAT:
        sys.exit("Not an encrypted report: read it as it is.")
    with open(key_path, encoding="ascii") as file:
        key = base64.b64decode(file.read().strip())
    data = base64.b64decode(sealed["data"])
    nonce, tag, cipher = data[:12], data[12:28], data[28:]
    plain = AESGCM(key).decrypt(nonce, cipher + tag, FORMAT.encode())
    sys.stdout.buffer.write(gzip.decompress(plain))


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(*sys.argv[1:])
