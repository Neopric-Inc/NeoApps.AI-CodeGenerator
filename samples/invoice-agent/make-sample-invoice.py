from reportlab.lib.pagesizes import letter
from reportlab.pdfgen import canvas
from reportlab.lib.colors import HexColor
c=canvas.Canvas('sample-invoice.pdf',pagesize=letter); W,H=letter
c.setFillColor(HexColor('#0f766e')); c.rect(0,H-110,W,110,fill=1,stroke=0)
c.setFillColor(HexColor('#ffffff')); c.setFont('Helvetica-Bold',22); c.drawString(48,H-60,'Harbourline Cleaning Services')
c.setFont('Helvetica',10); c.drawString(48,H-80,'88 Waterfront Dr, Moncton NB E1C 0A1  ·  accounts@harbourline.example  ·  HST 81244 5530 RT0001')
c.setFillColor(HexColor('#0f172a')); c.setFont('Helvetica-Bold',26); c.drawRightString(W-48,H-160,'INVOICE')
c.setFont('Helvetica',10)
for i,(k,v) in enumerate([('Invoice no.','HCS-2291'),('Invoice date','November 24, 2026'),('Terms','Net 15'),('Due date','December 9, 2026')]):
    c.drawRightString(W-150,H-185-i*16,k); c.setFont('Helvetica-Bold',10); c.drawRightString(W-48,H-185-i*16,v); c.setFont('Helvetica',10)
c.setFont('Helvetica-Bold',10); c.drawString(48,H-160,'Bill to'); c.setFont('Helvetica',10)
for i,l in enumerate(['Riverside Dental Group','Accounts payable','120 Main St, Moncton NB E1C 1B9']): c.drawString(48,H-176-i*14,l)
y=H-280; c.setFillColor(HexColor('#f1f5f9')); c.rect(40,y-6,W-80,22,fill=1,stroke=0); c.setFillColor(HexColor('#0f172a'))
c.setFont('Helvetica-Bold',10); c.drawString(48,y,'Description'); c.drawRightString(380,y,'Qty'); c.drawRightString(470,y,'Unit price'); c.drawRightString(W-48,y,'Amount')
c.setFont('Helvetica',10)
lines=[('Nightly office cleaning, November (20 visits)',20,85.00),('Window cleaning, interior and exterior',1,240.00),('Carpet deep clean, reception and waiting room',1,310.00),('Biohazard waste pickup',4,45.00)]
sub=0
for i,(d,q,u) in enumerate(lines):
    yy=y-28-i*24; a=q*u; sub+=a
    c.drawString(48,yy,d); c.drawRightString(380,yy,str(q)); c.drawRightString(470,yy,f'${u:,.2f}'); c.drawRightString(W-48,yy,f'${a:,.2f}')
    c.setStrokeColor(HexColor('#e2e8f0')); c.line(40,yy-8,W-40,yy-8)
tax=round(sub*0.15,2); tot=sub+tax; yy=y-28-len(lines)*24-20
for k,v,b in [('Subtotal',sub,False),('HST 15%',tax,False),('Total due (CAD)',tot,True)]:
    c.setFont('Helvetica-Bold' if b else 'Helvetica',12 if b else 10); c.drawRightString(470,yy,k); c.drawRightString(W-48,yy,f'${v:,.2f}'); yy-=20
c.setFont('Helvetica',9); c.setFillColor(HexColor('#475569')); c.drawString(48,90,'Please pay by e-transfer to accounts@harbourline.example or by cheque. Thank you for your business.')
c.save(); print(sub,tax,tot)
