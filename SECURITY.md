# Bezpieczeństwo / Security

## Zgłaszanie problemów

Jeśli znajdziesz lukę w Sweeply (np. sposób na podmianę aktualizacji albo obejście potwierdzeń), **nie opisuj jej publicznie w zgłoszeniach**. Napisz przez „Kontakt z administracją” w programie albo na adres e-mail podany na [stronie](https://sweeply-app.pages.dev). Odpowiadamy zwykle w ciągu kilku dni.

## Jak chronione są aktualizacje

- Sweeply pobiera aktualizacje wyłącznie z wydań tego repozytorium, przez HTTPS.
- Każde wydanie ma podpis wydawcy (`Sweeply.exe.sig`, ECDSA). Program sprawdza podpis przed instalacją i odrzuca plik bez poprawnego podpisu.
- Klucz podpisujący nigdy nie trafia do repozytorium ani na serwer.

## Pobieraj tylko z oficjalnych źródeł

- https://github.com/Fryzmek/Sweeply/releases
- https://sweeply-app.pages.dev

---

**English:** please report vulnerabilities privately via the in-app contact or the e-mail on the website, not in public issues. Updates are downloaded only from this repository's releases over HTTPS and are verified with an ECDSA publisher signature before installation.
