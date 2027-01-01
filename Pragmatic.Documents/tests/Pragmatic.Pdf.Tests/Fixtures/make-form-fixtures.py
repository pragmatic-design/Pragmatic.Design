# Writes the form fixtures with PyMuPDF 2.3 (MuPDF 1.28.7), the version the image of Pragmatic.Documents.Pdf.Conformance.Tests
# pins: python -I make-form-fixtures.py <folder>
#
# form-formats-pymupdf.pdf: text fields with the format, keystroke, validation and calculation scripts of Acrobat's AForm
#   library, as PyMuPDF writes them (JavaScript actions in /AA, the calculated field in /CO): a currency, a percent, a date, a
#   range-validated quantity and a total; a push button with a JavaScript action and a reset action; a comb field, a password
#   field and a rich-text field; a radio group of three buttons. PyMuPDF names every radio state True or False, so the
#   group's states are rewritten the way Acrobat writes them, 0, 1 and 2, with the export values in /Opt.
# form-xfa-pymupdf.pdf: a static XFA form with its AcroForm fallback: two text fields, and in /XFA a template and a datasets
#   packet holding other values than the fields, as a form saved by an XFA designer can.
# form-xfa-dynamic-pymupdf.pdf: a dynamic XFA form: /NeedsRendering true and no AcroForm field, which only an XFA
#   processor can show.
import sys

import pymupdf

folder = sys.argv[1]


def text(page, name, rect, value=None, **scripts):
    widget = pymupdf.Widget()
    widget.field_type = pymupdf.PDF_WIDGET_TYPE_TEXT
    widget.field_name = name
    widget.rect = pymupdf.Rect(*rect)
    widget.text_fontsize = 10
    if value is not None:
        widget.field_value = value
    for key, script in scripts.items():
        setattr(widget, key, script)
    page.add_widget(widget)
    return widget


def field_of(document, name):
    for page in document:
        for widget in page.widgets():
            if widget.field_name == name:
                parent = document.xref_get_key(widget.xref, "Parent")
                return int(parent[1].split()[0]) if parent[0] == "xref" else widget.xref
    raise KeyError(name)


def formats():
    document = pymupdf.open()
    page = document.new_page(width=420, height=400)
    page.insert_text((20, 30), "Formats, calculation and actions", fontsize=12)
    text(page, "amount", (20, 40, 200, 60), "1234.5",
         script_format='AFNumber_Format(2, 0, 0, 0, "€ ", true);',
         script_stroke='AFNumber_Keystroke(2, 0, 0, 0, "€ ", true);')
    text(page, "extra", (220, 40, 400, 60), "-20",
         script_format='AFNumber_Format(2, 2, 2, 0, "", false);',
         script_stroke='AFNumber_Keystroke(2, 2, 2, 0, "", false);')
    text(page, "rate", (20, 70, 200, 90), "0.125",
         script_format='AFPercent_Format(1, 0);',
         script_stroke='AFPercent_Keystroke(1, 0);')
    text(page, "due", (220, 70, 400, 90), "2026-03-05",
         script_format='AFDate_FormatEx("dd/mm/yyyy");',
         script_stroke='AFDate_KeystrokeEx("dd/mm/yyyy");')
    text(page, "quantity", (20, 100, 200, 120), "7",
         script_change='AFRange_Validate(true, 0, true, 100);')
    text(page, "total", (220, 100, 400, 120),
         script_format='AFNumber_Format(2, 0, 0, 0, "€ ", true);',
         script_calc='AFSimple_Calculate("SUM", new Array ("amount", "extra"));')
    text(page, "code", (20, 130, 200, 150), "AB12")
    text(page, "pin", (220, 130, 400, 150), "4321")
    text(page, "note", (20, 160, 400, 180), "Plain note")
    button = pymupdf.Widget()
    button.field_type = pymupdf.PDF_WIDGET_TYPE_BUTTON
    button.field_name = "hello"
    button.rect = pymupdf.Rect(20, 190, 120, 210)
    button.button_caption = "Hello"
    button.script = 'app.alert("Hello");'
    page.add_widget(button)
    reset = pymupdf.Widget()
    reset.field_type = pymupdf.PDF_WIDGET_TYPE_BUTTON
    reset.field_name = "clear"
    reset.rect = pymupdf.Rect(140, 190, 240, 210)
    reset.button_caption = "Clear"
    page.add_widget(reset)
    for i in range(3):
        radio = pymupdf.Widget()
        radio.field_type = pymupdf.PDF_WIDGET_TYPE_RADIOBUTTON
        radio.field_name = "payment"
        radio.rect = pymupdf.Rect(20 + 40 * i, 220, 36 + 40 * i, 236)
        radio.field_value = False
        page.add_widget(radio)
    document.save("/tmp/formats.pdf")
    document.close()

    # The flags, values and actions PyMuPDF has no property for, set on the objects it wrote.
    document = pymupdf.open("/tmp/formats.pdf")
    code = field_of(document, "code")
    document.xref_set_key(code, "Ff", str(1 << 24))  # comb
    document.xref_set_key(code, "MaxLen", "6")
    document.xref_set_key(field_of(document, "pin"), "Ff", str(1 << 13))  # password
    note = field_of(document, "note")
    document.xref_set_key(note, "Ff", str(1 << 25))  # rich text
    document.xref_set_key(note, "RV", pymupdf.get_pdf_str(
        '<?xml version="1.0"?><body xmlns="http://www.w3.org/1999/xhtml" xmlns:xfa="http://www.xfa.org/schema/xfa-data/1.0/"'
        ' xfa:APIVersion="Acrobat:11.0.0" xfa:spec="2.0.2"><p>Plain <b>note</b></p></body>'))
    for page in document:
        for widget in page.widgets():
            if widget.field_name == "clear":
                document.xref_set_key(widget.xref, "A", "<</S/ResetForm>>")
    payment = field_of(document, "payment")
    kids = [int(k.split()[0]) for k in document.xref_get_key(payment, "Kids")[1].strip("[]").split(" R") if k.strip()]
    for i, kid in enumerate(kids):
        off = document.xref_get_key(kid, "AP/N/Off")[1]
        on = next(document.xref_get_key(kid, "AP/N/" + state)[1] for state in ("True", "False")
                  if document.xref_get_key(kid, "AP/N/" + state)[0] == "xref")
        document.xref_set_key(kid, "AP/N", f"<</{i} {on}/Off {off}>>")
        document.xref_set_key(kid, "AS", "/1" if i == 1 else "/Off")
    document.xref_set_key(payment, "Opt", "[(card)(cash)(transfer)]")
    document.xref_set_key(payment, "V", "/1")
    document.xref_set_key(payment, "Ff", str((1 << 15) | (1 << 14)))  # radio, no toggle to off
    document.save(folder + "/form-formats-pymupdf.pdf", garbage=1)


XFA_TEMPLATE = b'''<template xmlns="http://www.xfa.org/schema/xfa-template/3.3/"><subform name="form1" layout="position">
<pageSet><pageArea name="Page1"><contentArea x="0" y="0" w="420pt" h="200pt"/><medium stock="custom" short="420pt" long="200pt"/></pageArea></pageSet>
<field name="name" x="20pt" y="40pt" w="180pt" h="20pt"><ui><textEdit/></ui></field>
<field name="city" x="220pt" y="40pt" w="180pt" h="20pt"><ui><textEdit/></ui></field>
</subform></template>'''

XFA_DATASETS = b'''<xfa:datasets xmlns:xfa="http://www.xfa.org/schema/xfa-data/1.0/"><xfa:data><form1><name>Ada Lovelace</name><city>London</city></form1></xfa:data></xfa:datasets>'''


def xfa(dynamic):
    document = pymupdf.open()
    page = document.new_page(width=420, height=200)
    page.insert_text((20, 30), "XFA with an AcroForm fallback" if not dynamic else "Please wait...", fontsize=12)
    if not dynamic:
        text(page, "form1[0].name[0]", (20, 40, 200, 60), "Grace Hopper")
        text(page, "form1[0].city[0]", (220, 40, 400, 60), "Arlington")
    else:
        text(page, "placeholder", (20, 40, 200, 60))
    name = "form-xfa-dynamic-pymupdf.pdf" if dynamic else "form-xfa-pymupdf.pdf"
    document.save("/tmp/" + name)
    document.close()

    document = pymupdf.open("/tmp/" + name)
    packets = []
    for packet, content in (("template", XFA_TEMPLATE), ("datasets", XFA_DATASETS)):
        xref = document.get_new_xref()
        document.update_object(xref, "<<>>")
        document.update_stream(xref, content)
        packets.append(f"({packet}) {xref} 0 R")
    catalog = document.pdf_catalog()
    document.xref_set_key(catalog, "AcroForm/XFA", "[" + " ".join(packets) + "]")
    if dynamic:
        document.xref_set_key(catalog, "NeedsRendering", "true")
        for page in document:
            for widget in page.widgets():
                document.xref_set_key(widget.xref, "Parent", "null")
        document.xref_set_key(catalog, "AcroForm/Fields", "[]")
        document.xref_set_key(document[0].xref, "Annots", "[]")
    document.save(folder + "/" + name, garbage=1)


formats()
xfa(dynamic=False)
xfa(dynamic=True)
