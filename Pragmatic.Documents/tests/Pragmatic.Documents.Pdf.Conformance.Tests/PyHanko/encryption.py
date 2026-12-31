"""Opens and writes encrypted PDFs with pyHanko and PyMuPDF, the independent implementations the encryption is checked
against, and prints one JSON object.

Usage:
  encryption.py mupdf FILE PASSWORD       PyMuPDF (MuPDF) opens FILE with PASSWORD: how it authenticated, the permissions
                                          it reads, the encryption it names, the first page's text
  encryption.py mupdf-open FILE           whether PyMuPDF opens FILE at all, and the error when it does not
  encryption.py password FILE PASSWORD    pyHanko's standard handler on FILE with PASSWORD: OWNER, USER or FAILED
  encryption.py pubkey-read FILE CERT KEY pyHanko's public-key handler opens FILE with the recipient's PEM certificate and
                                          PKCS#8 PEM key: the status, the permissions and the document's title
  encryption.py pubkey-write IN OUT CERT  pyHanko writes IN again as OUT, encrypted for the PEM certificate with AES-256,
                                          printing every permission except copying; without the ISO 32004 MAC
"""

import json
import sys

import pymupdf
from asn1crypto import keys
from pyhanko.keys import load_cert_from_pemder
from pyhanko.pdf_utils.crypt import PubKeySecurityHandler, SimpleEnvelopeKeyDecrypter
from pyhanko.pdf_utils.crypt.api import SecurityHandlerVersion
from pyhanko.pdf_utils.crypt.permissions import PubKeyPermissions
from pyhanko.pdf_utils.reader import PdfFileReader
from pyhanko.pdf_utils.writer import copy_into_new_writer


def mupdf(path, password):
    document = pymupdf.open(path)
    needs_pass = bool(document.needs_pass)
    authenticated = document.authenticate(password) if needs_pass else 0
    # Before a password authenticates MuPDF has no metadata to give, so the encryption it names is read only after.
    result = {'needs_pass': needs_pass, 'authenticated': authenticated, 'permissions': document.permissions,
              'encryption': (document.metadata or {}).get('encryption')}
    result['text'] = document[0].get_text().strip() if authenticated or not needs_pass else None
    return result


def mupdf_open(path):
    try:
        document = pymupdf.open(path)
    except Exception as error:  # what MuPDF raises for a file it cannot open is the answer this mode reports
        return {'opened': False, 'error': str(error)}
    return {'opened': True, 'needs_pass': bool(document.needs_pass)}


def password(path, value):
    with open(path, 'rb') as stream:
        return {'status': PdfFileReader(stream).decrypt(value).status.name}


def pubkey_read(path, cert_path, key_path):
    certificate = load_cert_from_pemder(cert_path)
    with open(key_path, 'rb') as stream:
        key = keys.PrivateKeyInfo.load(pem_body(stream.read()))
    with open(path, 'rb') as stream:
        reader = PdfFileReader(stream)
        result = reader.decrypt_pubkey(SimpleEnvelopeKeyDecrypter(certificate, key))
        opened = result.status.name != 'FAILED'  # without the key the title cannot be decrypted, so it is not read
        info = reader.trailer['/Info'] if opened and '/Info' in reader.trailer else {}
        return {'status': result.status.name,
                'permissions': int(result.permission_flags.as_uint32()) if result.permission_flags is not None else None,
                'title': str(info['/Title']) if '/Title' in info else None}


def pubkey_write(source, target, cert_path):
    certificate = load_cert_from_pemder(cert_path)
    with open(source, 'rb') as stream:
        writer = copy_into_new_writer(PdfFileReader(stream))
        permissions = PubKeyPermissions.allow_everything() & ~PubKeyPermissions.ALLOW_CONTENT_EXTRACTION
        handler = PubKeySecurityHandler.build_from_certs(
            [certificate], version=SecurityHandlerVersion.AES256, perms=permissions, pdf_mac=False)
        writer._assign_security_handler(handler)
        with open(target, 'wb') as output:
            writer.write(output)
    return {'written': target}


def pem_body(pem):
    import base64
    lines = [line for line in pem.decode('ascii').splitlines() if line and not line.startswith('-----')]
    return base64.b64decode(''.join(lines))


if __name__ == '__main__':
    mode, args = sys.argv[1], sys.argv[2:]
    handlers = {'mupdf': mupdf, 'mupdf-open': mupdf_open, 'password': password,
                'pubkey-read': pubkey_read, 'pubkey-write': pubkey_write}
    print(json.dumps(handlers[mode](*args)))
