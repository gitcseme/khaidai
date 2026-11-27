# Bill rules in Bangladesh

Type: research
Status: resolved
Blocked by: —
Map: [Khaidai MVP spec](../map.md)

## Question

What must a dine-in restaurant Bill in Bangladesh contain and calculate? Research current VAT rates and rules for restaurants (including any differences by restaurant class or AC/non-AC), service charge practice, rounding, mandatory fields on an itemised bill/receipt, and any NBR requirements such as EFD/SDC devices or e-invoicing that a software Bill must respect or integrate with.

## Answer

Findings: `research/bill-rules-bangladesh.md` on branch `research/bill-rules-bangladesh` (pushed, never merged).

- **VAT rate is per Restaurant:** 5% for an ordinary restaurant; 15% for a restaurant in a hotel of 3 stars or more, or one with a liquor bar. Restaurants on turnover tax charge no VAT. The rate has changed back and forth, so it must be configurable.
- **Service charge is taxed** (VAT & SD Act 2012, s.2(59)). VAT = rate × (items − discount + service charge). If menu prices include VAT, the VAT is gross × R/(100+R). Service charge is a per-Restaurant percentage shown as its own line.
- **Rounding:** no legal rule found. Store money in integer poisha, calculate VAT to 2 decimals on the whole Bill, and show any rounding to whole taka as a visible adjustment line, rounding down by default.
- **Layout:** follow the Mushak-6.3 fields. Restaurant name, address and BIN; a gapless serial Bill number; date and time. Buyer name and BIN are optional, but required above Tk 25,000. Each line carries description, quantity, unit price before tax, VAT rate and VAT amount, and total including tax. Then the grand total.
- **The Khaidai Bill is not the official VAT receipt.** In the areas NBR lists, restaurants must issue receipts from NBR-approved fiscal software (EFD/SDC/PKI POS), producing a "VAT Smart Challan" with a QR code and digital signature. The Khaidai Bill must not call itself Mushak-6.3, should map onto its fields, and should have a field to record the official challan number.
- **Uncertain:** primary SRO text for the current rates; any amendments to the invoice-field rules; the 2026 e-invoicing change; which areas the mandate covers; and no public NBR route for third-party software to integrate with fiscal devices.
