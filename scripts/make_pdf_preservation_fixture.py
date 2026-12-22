"""Create one deterministic synthetic PDF; never accesses Citavi or the network."""
import argparse
import io
import re
from pathlib import Path

from pypdf import PdfReader, PdfWriter
from reportlab.lib.pagesizes import A4
from reportlab.pdfgen import canvas


def build_bytes(case_marker=None):
    if case_marker is not None and not re.fullmatch(r"[A-Za-z0-9_-]{1,40}", case_marker):
        raise ValueError("Case marker must contain 1-40 ASCII letters, digits, hyphens or underscores")
    buffer = io.BytesIO()
    c = canvas.Canvas(buffer, pagesize=A4, invariant=1, pageCompression=0)
    c.setTitle('Synthetic PDF preservation fixture')
    c.setAuthor('Synthetic Test')
    c.setFont('Helvetica-Bold', 18)
    c.drawString(50, 790, 'PDF preservation test - page 1')
    if case_marker is not None:
        c.setFont('Helvetica', 9)
        c.drawString(50, 767, 'Case: ' + case_marker)
    c.setFont('Helvetica', 12)
    c.drawString(50, 741, 'Highlighted sentence: retain annotation and contents.')
    c.drawString(50, 690, 'A text-note icon appears on the right.')
    c.drawString(50, 650, 'Editable text field:')
    c.acroForm.textfield(name='review_note', tooltip='Synthetic editable note',
                        value=('C5 ' + case_marker if case_marker is not None else 'Synthetic note 2026'), x=50, y=610,
                        width=340, height=25, fontSize=(8 if case_marker is not None else 12),
                        borderWidth=1, forceBorder=True, fieldFlags='required')
    if case_marker is None:
        c.drawString(50, 550, 'Expected logical value: Synthetic note 2026')
    else:
        c.setFont('Helvetica', 8)
        c.drawString(50, 550, 'Expected logical value: C5 ' + case_marker)
        c.setFont('Helvetica', 12)
    c.drawString(50, 520, 'Bookmarks: Test start -> Form and checkbox.')
    c.showPage()
    c.setFont('Helvetica-Bold', 18)
    c.drawString(50, 790, 'PDF preservation test - page 2')
    if case_marker is not None:
        c.setFont('Helvetica', 9)
        c.drawString(50, 767, 'Case: ' + case_marker)
    c.setFont('Helvetica', 12)
    c.drawString(80, 740, 'Checked editable checkbox; expected value: Yes')
    c.acroForm.checkbox(name='review_checked', tooltip='Synthetic checked box',
                       checked=True, x=50, y=735, size=18,
                       buttonStyle='check', borderWidth=1,
                       forceBorder=True, fieldFlags='required')
    c.drawString(50, 680, 'This page is the target of the child bookmark.')
    c.save()
    writer = PdfWriter()
    writer.clone_document_from_reader(PdfReader(io.BytesIO(buffer.getvalue())))
    writer.add_annotation(0, {'/Subtype': '/Text', '/Rect': [445, 690, 465, 710],
                             '/Contents': 'Synthetic text note: preserve this comment.',
                             '/T': 'Synthetic Reviewer', '/Name': '/Comment',
                             '/Open': False, '/F': 4, '/C': [1, 0.85, 0]})
    writer.add_annotation(0, {'/Subtype': '/Highlight', '/Rect': [48, 737, 440, 754],
                             '/QuadPoints': [48, 754, 440, 754, 48, 737, 440, 737],
                             '/Contents': 'Synthetic highlight: retain markup and text.',
                             '/T': 'Synthetic Reviewer', '/F': 4, '/C': [1, 1, 0]})
    root = writer.add_outline_item('Test start', 0)
    writer.add_outline_item('Form and checkbox', 1, parent=root)
    writer.add_outline_item('Return to note', 0)
    output = io.BytesIO()
    writer.write(output)
    return output.getvalue()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, default=Path(__file__).with_name('preservation.pdf'))
    parser.add_argument('--case-marker', help='Optional unique C5 marker; default fixture remains unchanged')
    args = parser.parse_args()
    data = build_bytes(args.case_marker)
    with args.output.open('xb') as stream:
        stream.write(data)
    print(args.output)


if __name__ == '__main__':
    main()
