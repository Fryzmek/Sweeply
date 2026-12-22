<p align="center">
  <a href="https://sweeply-app.pages.dev"><img src="docs/banner.png" alt="Sweeply – komputer, który działa jak nowy" width="100%"></a>
</p>

<p align="center">
  <a href="https://github.com/Fryzmek/Sweeply/releases/latest"><img src="https://img.shields.io/github/v/release/Fryzmek/Sweeply?style=for-the-badge&label=wersja&color=3b82f6" alt="Wersja"></a>
  <a href="https://github.com/Fryzmek/Sweeply/releases"><img src="https://img.shields.io/github/downloads/Fryzmek/Sweeply/total?style=for-the-badge&label=pobrania&color=2dd4bf" alt="Pobrania"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?style=for-the-badge" alt="Windows 10 i 11">
</p>

<p align="center">
  <a href="https://github.com/Fryzmek/Sweeply/releases/latest/download/Sweeply.exe"><b>Pobierz Sweeply.exe</b></a> ·
  <a href="https://sweeply-app.pages.dev"><b>Strona</b></a> ·
  <a href="https://sweeply-app.pages.dev/zmiany"><b>Historia zmian</b></a> ·
  <a href="README.en.md">English</a>
</p>

---

**Sweeply** sprząta dysk, pokazuje, co spowalnia start i gry, aktualizuje programy i sterowniki oraz zapisuje, kiedy i dlaczego komputer się zacina. Każdą zmianę widzisz przed wykonaniem i możesz ją cofnąć. Bez reklam i bez telemetrii.

<p align="center"><img src="docs/screenshots/start.png" alt="Ekran startowy Sweeply" width="900"></p>

## Co potrafi

| | |
|---|---|
| **Czyszczenie plików** | Kosz, pliki tymczasowe, pamięć podręczna i stare aktualizacje Windows. „Porządek w Pobranych” znajduje stare instalatory. |
| **Analiza dysku** | Co zajmuje miejsce, największe foldery i pliki, mapa dysku. Usunięte pliki trafiają do Kosza. |
| **Autostart** | Wszystko, co uruchamia się z Windows, także aplikacje ze Sklepu, z oceną wpływu na start. |
| **Laboratorium FPS** | Mierzy gry po Twojej zgodzie, bez nakładki. Mówi, co ogranicza FPS i które ustawienia naprawdę pomagają. |
| **Raport zdrowia PC** | Ocena komputera w punktach i konkretne rzeczy do poprawy. |
| **Zmiany w systemie** | Lista wszystkiego, co Sweeply zmienił w Windows, z cofaniem. |
| **Czarna skrzynka** <sub>Plus</sub> | Zapisuje chwile, w których komputer zwolnił, także gdy Cię przy nim nie było, i wskazuje winny program. |
| **Aktualizacja programów** <sub>Plus</sub> | Codzienne sprawdzanie nowych wersji. Sweeply zamyka program, aktualizuje go i uruchamia ponownie. |
| **Sterowniki** <sub>Plus</sub> | Aktualizacje z Windows Update i katalogu Microsoft, naprawa urządzeń z błędem, kopia sterowników. |
| **Baterie urządzeń** <sub>Plus</sub> | Mysz, klawiatura, słuchawki i pad w jednym miejscu, z planem ładowania. [Obsługiwane urządzenia](docs/SUPPORTED_DEVICES.md) |

## Zrzuty ekranu

<table>
  <tr>
    <td width="50%"><img src="docs/screenshots/analiza-dysku.png" alt="Analiza dysku"><p align="center"><b>Analiza dysku</b></p></td>
    <td width="50%"><img src="docs/screenshots/czyszczenie.png" alt="Czyszczenie plików"><p align="center"><b>Czyszczenie plików</b></p></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/screenshots/autostart.png" alt="Autostart"><p align="center"><b>Autostart</b></p></td>
    <td width="50%"><img src="docs/screenshots/laboratorium-fps.png" alt="Laboratorium FPS"><p align="center"><b>Laboratorium FPS</b></p></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/screenshots/baterie-urzadzen.png" alt="Baterie urządzeń"><p align="center"><b>Baterie urządzeń</b></p></td>
    <td width="50%"><img src="docs/screenshots/czarna-skrzynka.png" alt="Czarna skrzynka"><p align="center"><b>Czarna skrzynka</b></p></td>
  </tr>
</table>

<sub>Zrzuty z przykładowymi danymi.</sub>

## Jak zacząć

1. Pobierz **[Sweeply.exe](https://github.com/Fryzmek/Sweeply/releases/latest/download/Sweeply.exe)**. Nie wymaga instalacji ani konta.
2. Uruchom plik. Sweeply prosi o uprawnienia administratora, bo część narzędzi zmienia ustawienia systemu.
3. Jeśli Windows SmartScreen ostrzeże o nieznanym wydawcy, wybierz „Więcej informacji” → „Uruchom mimo to”.

**Wymagania:** Windows 10 lub 11, 64-bit. Plik zawiera wszystko, co potrzebne do działania.

## Sweeply Plus

Wersja podstawowa jest darmowa bez ograniczeń czasowych. Plus odblokowuje aktualizacje programów i sterowników, Baterie urządzeń, zdrowie dysków, duplikaty, rejestr z kopią, raport prywatności i kopię ustawień. Ceny i zakup: **[sweeply-app.pages.dev/#cennik](https://sweeply-app.pages.dev/#cennik)**.

## Bezpieczeństwo aktualizacji

| | |
|---|---|
| **Skąd** | Tylko z wydań tego repozytorium, przez HTTPS. |
| **Weryfikacja** | Każda aktualizacja ma podpis wydawcy (`Sweeply.exe.sig`). Plik bez poprawnego podpisu nie zostanie zainstalowany. |
| **Zgoda** | Przed podmianą pliku Sweeply pyta o zgodę, chyba że włączysz automatyczne aktualizacje. |

Znalazłeś problem z bezpieczeństwem? Zobacz [SECURITY.md](SECURITY.md).

## Pomoc

- Błąd lub pomysł: [zgłoś na GitHubie](https://github.com/Fryzmek/Sweeply/issues/new/choose) albo użyj „Kontaktu z administracją” w programie.
- Pytania o zakup i klucz: [Moje konto](https://sweeply-app.pages.dev/konto) i FAQ na [stronie](https://sweeply-app.pages.dev/#faq).

---

<sub>Sweeply jest programem zamkniętym. To repozytorium służy do publikowania wydań, dokumentacji i zgłoszeń, a kod źródłowy nie jest udostępniany. Korzystanie z programu reguluje [licencja](LICENSE). Komponenty zewnętrzne: [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt). © 2026 Sweeply</sub>
