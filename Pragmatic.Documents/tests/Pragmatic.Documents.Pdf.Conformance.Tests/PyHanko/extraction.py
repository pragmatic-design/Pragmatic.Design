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
"""

import json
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


if __name__ == '__main__':
    mode, args = sys.argv[1], sys.argv[2:]
    handlers = {'chars': chars, 'labels': labels, 'fields': fields}
    print(json.dumps(handlers[mode](*args)))
