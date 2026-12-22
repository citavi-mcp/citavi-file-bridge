"""Create one bounded, deterministic synthetic PDF for a client-timeout test."""
import argparse
import hashlib
import io
import json
from pathlib import Path
import random

from PIL import Image
from pypdf import PdfReader
from reportlab.lib.pagesizes import A4
from reportlab.lib.utils import ImageReader
from reportlab.pdfgen import canvas

MAX_BYTES = 2621440


def build_bytes():
    noise = random.Random(0xC17A).randbytes(1280 * 1024)
    image = Image.frombytes('L', (1280, 1024), noise)
    stream = io.BytesIO()
    pdf = canvas.Canvas(stream, pagesize=A4, invariant=1, pageCompression=1)
    pdf.setTitle('Synthetic Citavi timeout fixture')
    pdf.setAuthor('Synthetic Test')
    pdf.setFont('Helvetica-Bold', 17)
    pdf.drawString(50, 790, 'Synthetic Citavi client-timeout fixture')
    pdf.setFont('Helvetica', 11)
    pdf.drawString(50, 765, 'One seeded grayscale image. Contains no private data.')
    pdf.drawString(50, 746, 'Preparation only: bounded input for one controlled test import.')
    pdf.drawImage(ImageReader(image), 50, 280, width=495, height=396)
    pdf.setFont('Helvetica', 10)
    pdf.drawString(50, 245, 'Image dimensions: 1280 x 1024 pixels; seed: 0xC17A.')
    pdf.drawString(50, 228, 'This file has no annotations, forms or bookmarks.')
    pdf.save()
    raw = stream.getvalue()
    if not 1048576 <= len(raw) <= 2097152 or len(raw) > MAX_BYTES:
        raise ValueError('Fixture size outside bounded 1-2 MiB target')
    return raw


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True, type=Path)
    path = parser.parse_args().output
    raw = build_bytes()
    with path.open('xb') as stream:
        stream.write(raw)
    reader = PdfReader(io.BytesIO(raw), strict=True)
    if len(reader.pages) != 1 or reader.get_fields() or reader.outline:
        raise ValueError('Unexpected pages or interactive content')
    if reader.pages[0].get('/Annots'):
        raise ValueError('Unexpected annotations')
    if build_bytes() != raw:
        raise ValueError('Non-reproducible generator')
    report = {'bytes': len(raw), 'sha256': hashlib.sha256(raw).hexdigest(),
              'pageCount': len(reader.pages), 'reproducible': True,
              'annotationCount': 0, 'formFieldCount': 0, 'bookmarkCount': 0,
              'seed': '0xC17A', 'imageDimensions': [1280, 1024],
              'hardCapBytes': MAX_BYTES, 'uploaded': False}
    print(json.dumps(report))


if __name__ == '__main__':
    main()
