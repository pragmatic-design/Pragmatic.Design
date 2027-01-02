"""Reads the characters of a PDF page with PyMuPDF, the independent implementation positioned extraction is checked against,
and prints one JSON object.

Usage:
  extraction.py chars FILE PAGE    every character MuPDF finds on PAGE (from 1): its text, the box MuPDF gives it and the
                                   origin on its baseline, in the page's default user space (points, origin at the bottom
                                   left, before /Rotate), as Pragmatic.Pdf reports them; spaces MuPDF would make up for a
                                   gap are not made up, and annotations are removed first
  extraction.py labels FILE        the label MuPDF shows for every page, in order, read from the /PageLabels tree
  extraction.py fields FILE        every form field widget MuPDF finds, page by page: its field's full name, type and value as
                                   MuPDF reads them, its on-state, the text MuPDF extracts inside its box with the appearances
                                   drawn, and how many pixels of its box are not white when MuPDF renders the page with them
  extraction.py print FILE         what a press reads of page 1 as MuPDF parses it: the media, bleed and trim boxes as the file
                                   states them, each colour space the page's resources name with its definition, the output
                                   intents, the colours MuPDF draws the page in (RGB, each channel rounded to a multiple of 8,
                                   with its pixel count, the 12 most frequent), and the warnings MuPDF gave while reading and
                                   drawing the file
"""

import json
import re
import sys

import pymupdf


def chars(path, page_number):
    document = pymupdf.open(path)
    page = document[int(page_number) - 1]
    # MuPDF's text includes what annotations and form fields draw; positioned extraction reads the page's content only.
    widget = page.first_widget
    while widget:
        widget = page.delete_widget(widget)
    annot = page.first_annot
    while annot:
        annot = page.delete_annot(annot)
    to_pdf = ~page.transformation_matrix  # MuPDF's top-down page space back to the file's default user space
    flags = pymupdf.TEXTFLAGS_RAWDICT | pymupdf.TEXT_INHIBIT_SPACES
    found = []
    for block in page.get_text('rawdict', flags=flags)['blocks']:
        for line in block.get('lines', []):
            for span in line['spans']:
                for char in span['chars']:
                    box = pymupdf.Rect(char['bbox']) * to_pdf
                    origin = pymupdf.Point(char['origin']) * to_pdf
                    found.append({'c': char['c'], 'left': box.x0, 'bottom': box.y0, 'right': box.x1, 'top': box.y1,
                                  'x': origin.x, 'y': origin.y, 'size': span['size'], 'font': span['font']})
    return {'chars': found}


def labels(path):
    document = pymupdf.open(path)
    return {'labels': [page.get_label() for page in document]}


def fields(path):
    document = pymupdf.open(path)
    buttons = (pymupdf.PDF_WIDGET_TYPE_CHECKBOX, pymupdf.PDF_WIDGET_TYPE_RADIOBUTTON)
    found = []
    for number, page in enumerate(document, start=1):
        pixmap = page.get_pixmap(dpi=144, annots=True)
        scale = pixmap.width / page.rect.width
        for widget in page.widgets():
            rect = widget.rect
            ink = 0
            for y in range(max(0, int(rect.y0 * scale)), min(pixmap.height, int(rect.y1 * scale))):
                for x in range(max(0, int(rect.x0 * scale)), min(pixmap.width, int(rect.x1 * scale))):
                    if min(pixmap.pixel(x, y)[:3]) < 200:
                        ink += 1
            found.append({'page': number, 'name': widget.field_name, 'type': widget.field_type_string,
                          'value': widget.field_value, 'on': widget.on_state() if widget.field_type in buttons else None,
                          'text': page.get_textbox(rect).strip(), 'ink': ink})
    return {'fields': found}


def dict_keys(text):
    """The keys of a dictionary MuPDF wrote out as text: the names at its top level that stand where a key goes."""
    keys, depth, i, expecting_key = [], 0, 0, True
    while i < len(text):
        if text.startswith('<<', i):
            depth += 1
            i += 2
            if depth > 1:
                expecting_key = False
            continue
        if text.startswith('>>', i):
            depth -= 1
            i += 2
            if depth == 1:
                expecting_key = True
            continue
        c = text[i]
        if c == '[':
            depth += 1
            expecting_key = False
        elif c == ']':
            depth -= 1
            if depth == 1:
                expecting_key = True
        elif c == '/' and depth == 1:
            j = i + 1
            while j < len(text) and text[j] not in ' /[]<>()\n\r\t':
                j += 1
            if expecting_key:
                keys.append(text[i + 1:j])
            expecting_key = not expecting_key
            i = j
            continue
        elif depth == 1 and not expecting_key and not c.isspace():
            # A value that is not a name, array or dictionary: a number or a reference, which ends at the next key.
            j = i
            while j < len(text) and text[j] not in '/>':
                j += 1
            expecting_key = True
            i = j
            continue
        i += 1
    return keys


def press(path):
    pymupdf.TOOLS.mupdf_warnings()  # clear what an earlier call left
    document = pymupdf.open(path)
    page = document[0]
    boxes = {key: document.xref_get_key(page.xref, key)[1] for key in ('MediaBox', 'BleedBox', 'TrimBox')}
    spaces = {}
    kind, value = document.xref_get_key(page.xref, 'Resources')
    resources = int(value.split()[0]) if kind == 'xref' else page.xref
    space_kind, space_value = document.xref_get_key(resources, 'ColorSpace')
    if space_kind == 'dict':
        for key in dict_keys(space_value):
            entry_kind, entry = document.xref_get_key(resources, 'ColorSpace/' + key)
            spaces[key] = document.xref_object(int(entry.split()[0])) if entry_kind == 'xref' else entry
    intents = [document.xref_object(int(ref.split()[0])) for ref in
               re.findall(r'\d+ 0 R', document.xref_get_key(document.pdf_catalog(), 'OutputIntents')[1])]
    pixmap = page.get_pixmap(dpi=72, colorspace=pymupdf.csRGB, alpha=False)
    counts = {}
    samples = pixmap.samples
    for i in range(0, len(samples), 3):
        colour = (samples[i] // 8 * 8, samples[i + 1] // 8 * 8, samples[i + 2] // 8 * 8)
        counts[colour] = counts.get(colour, 0) + 1
    colours = sorted(counts.items(), key=lambda item: -item[1])[:12]
    return {'boxes': boxes, 'spaces': spaces, 'intents': intents,
            'colours': [{'rgb': list(rgb), 'pixels': n} for rgb, n in colours],
            'warnings': pymupdf.TOOLS.mupdf_warnings()}


if __name__ == '__main__':
    mode, args = sys.argv[1], sys.argv[2:]
    handlers = {'chars': chars, 'labels': labels, 'fields': fields, 'print': press}
    print(json.dumps(handlers[mode](*args)))
