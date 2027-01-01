# Reader fixtures

The files the reader tests open. None is hand-made: each has a known origin. They came with the managed engine from
the spike it was written in (#851), where they were generated.

| File | Origin |
|---|---|
| `sample-managed.pdf` | A showcase document written by the managed engine: classic cross-reference table, Flate streams, footnotes, outline, links, barcodes, XMP. |
| `typst-1000.pdf` | A 1,000-row report through the Typst renderer this engine replaces: a cross-reference stream with several `/Index` ranges, no object streams. |
| `migradoc-1000.pdf` | The same report through PDFsharp/MigraDoc 6.2.4: classic table. |
| `invoice-*.pdf`, `payslips-batch.pdf` | The PDFs `Pragmatic.Documents.Pdf.Tests` wrote with the Typst renderer. |
| `sample-objstm.pdf` | `sample-managed.pdf` saved by PyMuPDF 1.27.1 with `use_objstms=1`: cross-reference stream and object streams. |
| `sample-ascii.pdf` | PyMuPDF `ascii=True`: ASCIIHex-encoded streams. |
| `sample-rc4-40.pdf`, `sample-rc4-128.pdf`, `sample-aes-128.pdf`, `sample-aes-256.pdf` | PyMuPDF standard encryption, empty user password, owner password `owner`. |
| `sample-aes-128-user.pdf`, `sample-aes-256-user.pdf` | As above with user password `secret`. |
| `saslprep-aes-256.pdf` | pyHanko 0.38.3, AES-256 revision 6, empty user password, owner password `pass` U+1680 `wo` U+0301 `rd` U+00AD, which SASLprep prepares to `pass wórd`; written by `make-saslprep-fixture.py` (`python -I make-saslprep-fixture.py <out>` in the pyHanko image of `Pragmatic.Documents.Pdf.Conformance.Tests`). |
| `sample-incremental.pdf` | `sample-managed.pdf` with its subject changed and saved incrementally by PyMuPDF: two cross-reference sections linked by `/Prev`. |
| `sample-shifted.pdf` | `sample-managed.pdf` with seven bytes of comment inserted after the header: every cross-reference offset is wrong. |
| `sample-no-xref.pdf` | `sample-managed.pdf` cut before its cross-reference table: no table, no trailer. |
| `form-pymupdf.pdf` | A one-page form made by PyMuPDF: text, multiline text, two check boxes, a combo box, some with values. |
| `form-formats-pymupdf.pdf` | PyMuPDF 2.3 (MuPDF 1.28.7) in the pyHanko image of `Pragmatic.Documents.Pdf.Conformance.Tests`, written by `make-form-fixtures.py` (`python -I make-form-fixtures.py <out>`): fields with Acrobat number, percent and date formats, a range, a calculated total in `/CO`, a comb, a password, a rich-text field, two push buttons with a script and a reset, and a radio group whose buttons are in the states 0, 1 and 2 with export values in `/Opt`. |
| `form-xfa-pymupdf.pdf` | The same script: two text fields under `form1[0]` and an XFA form (template and datasets packets) whose data differs from the fields, as a static XFA form's fallback. |
| `form-xfa-dynamic-pymupdf.pdf` | The same script: an XFA form with `/NeedsRendering` and no AcroForm fields, a dynamic form with no fallback. |
| `interlaced.png` | A 64×48 RGBA Adam7-interlaced PNG written by a script (pixel (x, y) = (4x, 5y, 128), alpha 0 in the 16×16 top-left corner), since Pillow does not interlace on save. |
| `big.jpg` | A 1600×1200 gradient from Pillow at quality 92. |
| `redaction-acceptance.pdf` | Written by `RedactionFixture.File()` (`Redaction/RedactionFixture.cs`): secrets in digits, in three fonts and encodings, a kerned array, a form another page draws, a JPEG and a Flate image, a text field, a turned page. `RedactionAcceptanceTests.The_committed_fixture_is_the_file_the_fixture_writes` fails when the two drift, and writes the new file beside the test binaries to copy over. The container suite redacts it for PyMuPDF to read. |

Every PDF here is opened by `ReaderTests.Every_fixture_opens_with_the_page_count_pdfpig_finds`: a file added to this
folder is tested against PdfPig with no other change.
