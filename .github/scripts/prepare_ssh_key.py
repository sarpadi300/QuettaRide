"""Prepare the GitHub Actions SSH identity without logging secret material."""
import base64
import binascii
import os
from pathlib import Path
import subprocess
import textwrap


def prepare(value):
    value = value.strip().lstrip("\ufeff").strip()
    if not value:
        raise ValueError("The VPS_SSH_KEY secret is empty.")
    if value.startswith(("ssh-", "ecdsa-sha2-", "sk-")):
        raise ValueError("VPS_SSH_KEY contains a public key. The secret needs the private key file.")
    if value.startswith(("%USERPROFILE%", "$env:", "~", "/", "C:\\", "c:\\")):
        raise ValueError("VPS_SSH_KEY contains a file path. Save the contents of the private key file.")
    value = value.replace("\\r\\n", "\n").replace("\\n", "\n")
    value = value.replace("\r\n", "\n").replace("\r", "\n").strip()
    begin, end = "-----BEGIN OPENSSH PRIVATE KEY-----", "-----END OPENSSH PRIVATE KEY-----"
    if value.startswith("-----BEGIN ") and not value.startswith(begin):
        return value + "\n"  # Let ssh-keygen validate other private key formats.
    body = "".join(value.removeprefix(begin).removesuffix(end).split())
    try:
        decoded = base64.b64decode(body, validate=True)
    except (ValueError, binascii.Error):
        decoded = b""
    if not decoded.startswith(b"openssh-key-v1\0"):
        raise ValueError("VPS_SSH_KEY does not contain a complete OpenSSH private key.")
    return "\n".join([begin, *textwrap.wrap(body, 70), end, ""])


if __name__ == "__main__":
    dest = Path.home() / ".ssh" / "id_ed25519"
    try:
        key = prepare(os.environ.pop("SSH_KEY", ""))
        with os.fdopen(os.open(dest, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600), "wb") as out:
            out.write(key.encode("utf-8"))
    except ValueError as error:
        raise SystemExit(str(error))
    result = subprocess.run(
        ["ssh-keygen", "-y", "-P", "", "-f", str(dest)],
        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
    )
    if result.returncode:
        dest.unlink()
        raise SystemExit("SSH could not open VPS_SSH_KEY. Check for an incomplete copy or a passphrase.")
