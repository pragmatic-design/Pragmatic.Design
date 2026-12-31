# Writes saslprep-aes-256.pdf: one page titled "SASLprep", AES-256 (revision 6) by pyHanko 0.38.3, an empty user password
# and an owner password that SASLprep (RFC 4013) changes and NFKC alone does not: an Ogham space mark (U+1680, a
# non-ASCII space mapped to U+0020), an "o" with a combining acute accent (U+0301, composed by NFKC) and a soft
# hyphen (U+00AD, mapped to nothing). No ISO 32004 MAC, so readers without PDF 2.0 MAC support open it.
import sys
from pyhanko.pdf_utils import generic
from pyhanko.pdf_utils.crypt import StandardSecurityHandler
from pyhanko.pdf_utils.writer import PdfFileWriter

OWNER = "pass wórd­"

writer = PdfFileWriter()
page = generic.DictionaryObject({
    generic.NameObject('/Type'): generic.NameObject('/Page'),
    generic.NameObject('/MediaBox'): generic.ArrayObject([generic.NumberObject(v) for v in (0, 0, 200, 200)]),
})
writer.insert_page(page)
writer.set_info(generic.DictionaryObject({generic.NameObject('/Title'): generic.TextStringObject('SASLprep')}))
writer._assign_security_handler(StandardSecurityHandler.build_from_pw(OWNER, desired_user_pass="", pdf_mac=False))
with open(sys.argv[1], 'wb') as output:
    writer.write(output)
