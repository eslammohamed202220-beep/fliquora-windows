"""Generate small, macro-free Office regression fixtures. No Office automation."""
from pathlib import Path
from openpyxl import Workbook
from openpyxl.styles import Font
from pptx import Presentation
from pptx.util import Inches

root = Path(__file__).resolve().parent.parent / 'test/Fliquora.Tests/Fixtures'
root.mkdir(parents=True, exist_ok=True)
workbook = Workbook()
sheet = workbook.active
sheet.title = 'Sales'
sheet.append(['Item', 'Amount'])
sheet.append(['Sample', 42])
sheet['A1'].font = Font(bold=True)
sheet.column_dimensions['A'].width = 24
sheet.print_area = 'A1:B2'
notes = workbook.create_sheet('Notes')
notes.append(['Message'])
notes.append(['Fixture value'])
workbook.save(root / 'sample.xlsx')
presentation = Presentation()
for index in range(2):
    slide = presentation.slides.add_slide(presentation.slide_layouts[6])
    text = slide.shapes.add_textbox(Inches(1), Inches(1), Inches(7), Inches(2))
    text.text_frame.text = f'Fliquora test slide {index + 1}'
presentation.save(root / 'sample.pptx')
