<p align="center">
  <a href="https://github.com/Fryzmek/Sweeply/releases/latest"><img src="docs/banner.png" alt="Sweeply, sprzątanie i diagnostyka Windows" width="100%"></a>
</p>

<p align="center"><b>Pomocnik dla Windows: sprząta, pilnuje porządku i podpowiada, co warto poprawić.</b><br>
szybkie czyszczenie · mapa dysku · usługi · raport zdrowia · baterie urządzeń</p>

<p align="center"><a href="https://sweeply-app.pages.dev"><b>🌐 Strona internetowa: sweeply-app.pages.dev</b></a></p>

<p align="center">
  <a href="https://github.com/Fryzmek/Sweeply/releases/latest"><img src="https://img.shields.io/github/v/release/Fryzmek/Sweeply?style=flat-square&label=wersja&color=3b82f6" alt="Wersja"></a>
  <a href="https://github.com/Fryzmek/Sweeply/releases"><img src="https://img.shields.io/github/downloads/Fryzmek/Sweeply/total?style=flat-square&label=pobrania&color=2dd4bf" alt="Pobrania"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?style=flat-square" alt="Windows 10 i 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licencja-PolyForm%20Noncommercial-8b5cf6?style=flat-square" alt="Licencja"></a>
  <a href="README.en.md"><img src="https://img.shields.io/badge/README-English-64748b?style=flat-square" alt="English"></a>
</p>

<p align="center">
  <a href="docs/SUPPORTED_DEVICES.md"><img src="https://img.shields.io/badge/%F0%9F%94%8B%20Obs%C5%82ugiwane%20urz%C4%85dzenia-zobacz%20list%C4%99-2dd4bf?style=for-the-badge" alt="Obsługiwane urządzenia"></a>
</p>

<p align="center">
  <img src="docs/screenshots/przeglad.gif" alt="Przegląd Sweeply" width="860">
</p>

## Zacznij

1. Pobierz `Sweeply.exe` ze strony [Wydań](https://github.com/Fryzmek/Sweeply/releases/latest).
2. Uruchom plik. Aplikacja prosi o uprawnienia administratora, bo część narzędzi zmienia ustawienia systemu.
3. Windows SmartScreen może ostrzec o nieznanym wydawcy, bo plik nie ma płatnego certyfikatu Authenticode. Wybierz „Więcej informacji" i „Uruchom mimo to". Suma SHA-256 jest w opisie każdego wydania.

Budowanie ze źródeł: .NET 8 SDK, potem `dotnet publish src/Sweeply.App -c Release -r win-x64`.

## Najważniejsze

### 🗺 Mapa dysku
Wykres największych folderów i plików. Klik wchodzi głębiej, „Otwórz w Eksploratorze" przenosi prosto do folderu. Kolory pokazują typ plików, a usuwanie idzie do Kosza. Ostatni skan jest zapamiętany, więc wynik widać od razu po uruchomieniu, a przycisk **Co urosło** porównuje dwa ostatnie skany i wskazuje foldery, które najbardziej urosły. Nad listą jest pole szukania po nazwie. Skanowanie działa równolegle i jest wyraźnie szybsze.

<p align="center"><img src="docs/screenshots/02-mapa-dysku.png" alt="Mapa dysku" width="820"></p>

### 🛠 Narzędzia systemowe i usługi Windows
Podgląd RAM i procesów, puste foldery, duże pliki, uszkodzone skróty, cache ikon, profil Granie. **Usługi Windows** zmieniają tylko typ uruchomienia (Ręczny lub Wyłączony), zapisują poprzednią wartość i mają przycisk **Cofnij**. Usługi krytyczne są zablokowane.

<p align="center"><img src="docs/screenshots/04-uslugi-windows.png" alt="Usługi Windows" width="820"></p>

### 🩺 Raport zdrowia PC
Ocena 0–100, dyski, pamięć i autostart, a do tego sekcja **Start systemu** z wpływem programów na czas uruchamiania. Pod wynikiem widać trend z ostatnich dni. Na stronie głównej jest karta **Twój tydzień** z odzyskanym miejscem i aktualizacjami.

<p align="center"><img src="docs/screenshots/05-raport-zdrowia.png" alt="Raport zdrowia PC" width="820"></p>

### 🔋 Baterie urządzeń <sub>Plus</sub>
Myszy, klawiatury, słuchawki i pady. Podczas ładowania widać napis „Ładowanie" i szacowany czas do pełna, liczony z kolejnych odczytów. Obsługa urządzeń SteelSeries, Logitech, Razer, HyperX, Corsair i kontrolerów PlayStation. Wpisy Logitech HID++ i Razer są nowe i testowane tylko na sztucznych ramkach.

👉 **[Pełna lista obsługiwanych urządzeń](docs/SUPPORTED_DEVICES.md)**

<p align="center"><img src="docs/screenshots/06-baterie-urzadzen.png" alt="Baterie urządzeń" width="820"></p>

### 🧹 Szybkie czyszczenie
Jedno kliknięcie na stronie głównej albo w menu zasobnika: Sweeply czyści pliki tymczasowe i cache, a po wszystkim pokazuje, ile miejsca odzyskano. Wyniki zbierają się w karcie **Twój tydzień**. Możesz też uruchomić je bez okna, np. z Harmonogramu zadań: `Sweeply.exe --quick-clean` (wynik trafia do `%LOCALAPPDATA%\Sweeply\quick-clean.log`). Gdy zrobi się mało miejsca na dysku albo uzbiera się dużo śmieci, dostajesz powiadomienie w tle.

### ✨ I jeszcze
Czyszczenie plików z podglądem, wyszukiwarka funkcji (pole Szukaj), skróty klawiszowe, cache przeglądarek bez haseł i sesji, autostart, programy i gry, aktualizacje programów i sterowników z punktem przywracania, duplikaty plików, optymalizacja rejestru z kopią zapasową, raport prywatności i kopia ustawień na koncie (Plus). Domyślny motyw to spokojna szarość z efektami, a tryb „Prosty wygląd" wyłącza efekty.

## Plus
Funkcje oznaczone jako Plus wymagają klucza Sweeply Plus. W publicznej wersji z tego repozytorium nie ma kont, reklam ani telemetrii.

## Aktualizacje i bezpieczeństwo

| | |
|---|---|
| **Skąd** | Tylko `github.com` i `githubusercontent.com` przez HTTPS, z tego repozytorium. |
| **Zgoda** | Przed podmianą plików aplikacja pyta o zgodę, chyba że włączysz automatyczne aktualizacje. |
| **Weryfikacja** | Suma SHA-256 oraz, od wersji 1.4.2, podpis ECDSA wydawcy (`Sweeply.exe.sig`). Podpis chroni aktualizacje, ale nie usuwa ostrzeżenia SmartScreen. |

## Wymagania
Windows 10 lub 11 (x64). Wersja z wydań jest samodzielna. Do budowania ze źródeł potrzebny jest .NET 8 SDK.

---
[PolyForm Noncommercial 1.0.0](LICENSE) · kod dostępny do wglądu i użytku niekomercyjnego (to nie licencja OSI) · [komponenty zewnętrzne](src/Sweeply.App/THIRD_PARTY_NOTICES.txt) · © Fryzmek
