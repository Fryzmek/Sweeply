# Sweeply

**Czyszczenie i optymalizacja Windows w jednym, lekkim programie.**

> English version: [README.en.md](README.en.md)

**VirusTotal:** https://www.virustotal.com/gui/file/939fe46afc739df23cd5a6c5e2847af03398574ca353417b498ef41065da76e3?nocache=1


## Co potrafi

- **Analiza dysku**: widzisz, co zajmuje miejsce. Menu prawego przycisku, usuwanie do Kosza lub trwale, dodatkowe potwierdzenie przy dużych ilościach danych
- **Czyszczenie**: pliki tymczasowe, cache, pozostałości po programach
- **Duplikaty**: lista posortowana według zmarnowanego miejsca
- **Autostart**: podgląd na żywo, włączanie i wyłączanie jednym kliknięciem
- **Programy**: zwykłe aplikacje oraz gry ze Steam, Epic i Sklepu Microsoft, odinstalowanie z wymuszeniem usunięcia pozostałości
- **Battery Hub**: stan baterii urządzeń peryferyjnych
- **Sterowniki**: wyszukiwanie i aktualizacja po jednym
- **Tryb gry**, **optymalizator rejestru** (także automatyczny), **raport zdrowia komputera** i zarządzanie dyskami (optymalizacja, chkdsk, TRIM)

## Pobieranie

Gotowy plik `.exe` znajdziesz w zakładce [Releases](../../releases). Nie musisz niczego budować.

Windows SmartScreen może pokazać ostrzeżenie dla nowego, niepodpisanego programu. Wybierz „Więcej informacji”, potem „Uruchom mimo to”. Kod jest otwarty, a plik możesz sprawdzić na VirusTotal.

## Budowanie ze źródeł

Wymagania: Windows, .NET 8 SDK.

```bat
build.bat
```

## Prywatność

Wersja publiczna nie ma kont, reklam ani telemetrii. Program działa lokalnie.

## Licencja

[PolyForm Noncommercial 1.0.0](LICENSE): kod możesz czytać, uruchamiać, modyfikować i forkować do użytku niekomercyjnego. To licencja *source-available*, a nie open source w rozumieniu OSI.

## Zgłaszanie błędów

Użyj zakładki Issues. Podaj wersję Windows i opisz, co się stało.
