# 08: Tables, QR cards and the Table Code

**What to build:** A Manager sets up Tables and prints their QR cards; a Guest who scans must enter the Table's 4-digit Table Code, told to them by Staff, to join the Table. See the spec's "Restaurant, Tables and Go live" and "Table Code and joining".

**Blocked by:** 03 Khaidai Admin, Restaurants and tenant isolation

**Status:** ready-for-agent

- [ ] Managers add Tables by label and delete them; each Table's QR code is permanent and encodes a short URL
- [ ] The server makes a print-ready PDF with one card per Table: Restaurant name, Table label, QR code, short URL, "Ask Staff for your Table Code" in Bangla and English
- [ ] Every Table has a 4-digit Table Code; every Staff Role sees the current code for every Table
- [ ] A phone must enter the current code before it can join or send a Round; 5 wrong tries, then 5 minutes' wait, with tries left shown
- [ ] A phone that entered the code stays joined after a refresh or reconnect until the Order closes
