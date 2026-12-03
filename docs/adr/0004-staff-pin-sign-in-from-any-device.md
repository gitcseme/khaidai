# Staff sign in with a 4-digit PIN from any device, with escalating lockouts

Staff (including Owners, who see sales reports) sign in with phone number + 4-digit PIN from any browser. Devices are not paired to the Restaurant first, because Restaurants need it to be that simple. A 4-digit PIN with only a 5-minute lock after 5 wrong tries falls to unattended guessing in a few days (about 1,440 guesses a day against 10,000 PINs). So lockouts escalate: **3 lockouts in a row lock the account until its PIN is cleared** by a Manager (or by an Owner, for a Manager or Owner), and Managers and Owners see the lockouts. Khaidai Admin, who can reach every tenant, signs in separately with email + password + TOTP.

## Considered Options

- **Pairing each device first (a Manager approves it), then PIN**: stronger, rejected as too much friction for Restaurants.
- **A 6-digit PIN**: only 100× harder to guess and harder to remember. Escalating lockouts close the gap instead.
