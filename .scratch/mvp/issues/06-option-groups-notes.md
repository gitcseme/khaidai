# 06: Option Groups, line notes and frozen Round lines

**What to build:** Menu Items get Option Groups, Guests pick Options and add a note, and every sent line keeps its price and Options forever. See the spec's Menu and "Cart, Round and Order".

**Blocked by:** 05 Menu editor and the bilingual Guest Menu

**Status:** ready-for-agent

- [ ] Flat Option Groups: pick-one or pick-several (optional maximum), required or optional; Options with bilingual names, a whole-taka price addition and an optional serves-N override
- [ ] Detail page: required groups must be picked before adding; price and serves-N update as Options are picked
- [ ] A Cart line is a Menu Item plus chosen Options, quantity and an optional note of up to 100 characters
- [ ] On arrival each line freezes its unit price (base + Options), Option names and note; later Menu edits never change a sent line
- [ ] The Kitchen sees each line's Options and note
