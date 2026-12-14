# Bezpieczeństwo

Znalazłeś lukę? Nie zgłaszaj jej publicznie w Issues — napisz prywatnie przez
GitHub → Security → "Report a vulnerability".

Sekretów (klucze Stripe, token admina, klucz podpisu licencji) **nie ma w repo**.
Serwer licencji czyta je ze zmiennych środowiskowych (`SWEEPLY_ADMIN_TOKEN`, `STRIPE_*`).
