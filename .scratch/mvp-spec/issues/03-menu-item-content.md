# Menu Item content model

Type: grilling
Status: resolved
Blocked by: —
Map: [Khaidai MVP spec](../map.md)

## Question

What does a Menu Item carry in the MVP: photos (how many, who supplies them), price, ingredients, serves-N, Bangla/English text, dietary or spice tags, sold-out/availability (per day or time window), and options or variants such as size or spice level that change the price? How are Categories ordered and shown?

## Comments

- From Guest journey: the detail page needs a **video** (in the MVP, uploaded by the Restaurant, optional, first in the gallery) as well as photos. Decide how many videos are allowed, the maximum length, and whether a poster frame is required. Copying picks ("me too") must carry a Menu Item's chosen options along, so the options model has to be copyable per line.

## Answer

Resolved by grilling. New terms (Khaidai Admin, Serving Hours, Option Group, Option) are in `GLOSSARY.md`, and the definition of Guest now covers browsing from a distance.

**Text.** Name, short description (for the Menu row), long description and ingredients, each in Bangla and English. The name is required in at least one language; everything else is optional. When a language is missing, the Guest sees the other one. Each Restaurant sets the default language Guests see first. Category names are in Bangla and English too.

**Price.** A Menu Item's price and its Options' prices are entered in **whole taka**. The Bill still works in poisha, so VAT and service charge are exact to 2 decimals (e.g. ৳12.75), and the visible rounding line brings the total down to whole taka. "Menu prices include VAT" is one yes/no setting per Restaurant. **A sent line keeps its price and Options forever.** A price change during service affects only Carts and Plans.

**Option Groups.** A Menu Item can have flat Option Groups (e.g. Portion, Spice, Extras). Each group is pick-one or pick-several (with an optional maximum), and required or optional. Each Option can add a whole-taka amount to the price. Line price = base price + the chosen Options, e.g. "Kacchi Biryani: Full, Hot, Extra egg, ৳600". There are no Option Groups nested inside Options. A Cart line is a Menu Item plus its chosen Options, and "me too" copies that exactly.

**Notes on a line.** A Guest can add a free-text note of up to 100 characters to a Cart line (e.g. "less oil"), which the kitchen sees on the Round. "Me too" copies the Options but not the note.

**Serves N.** Optional, and can be a number or a range ("2–3"). An Option can override it (Half serves 1, Full serves 2–3), and the detail page updates as the Guest picks.

**Photos and video.** Both are optional. For each Restaurant, Khaidai Admin sets **the maximum photos per Menu Item** (default 3, up to 10) and **whether video is allowed** (default off). Lowering a limit keeps media that's already uploaded and only blocks new uploads. The first photo is the Menu thumbnail. An item with no photo shows a placeholder (its initials on the Category colour). Video: at most 1 per Menu Item, up to 15 seconds (lowered from 30 s by Architecture and stack). Its poster frame is taken automatically and the Restaurant can change it. It plays only on tap, starting muted.

**Tags.** A fixed list Khaidai defines: Vegetarian, Contains beef, Contains seafood, Contains nuts, and a spice level from 0 to 3 chillies. Halal is assumed, not tagged. Restaurants can't add their own tags. Guests can filter the Menu by Vegetarian and "No beef".

**Availability.**
- **Sold Out** applies to whole Menu Items only, never to a single Option. When an Option runs out, Kitchen Voids it, or the Restaurant edits the Option off the Menu.
- **Hidden**: a Menu Item stays on the Menu but Guests don't see it (a draft or seasonal item).
- **Serving Hours** are set per Category (e.g. Breakfast 7:00–11:00). Outside them, the Category's items are shown greyed out as "available from 7:00", not hidden, so Plans still work.

**Categories.** Every Menu Item is in exactly one Category. The Restaurant orders Categories, and items within each Category, by dragging.

**Set menus** (e.g. "Set Menu A: polao, roast, borhani") are ordinary Menu Items whose description lists what's included. A combo type that tracks its parts is out of the MVP.
