# Obsługiwane urządzenia w Bateriach urządzeń

Lista urządzeń, których poziom baterii Sweeply potrafi odczytać (funkcja **Plus**). [Wróć do README](../README.md) · [English](SUPPORTED_DEVICES.en.md)

Jeden wiersz może obejmować kilka modeli lub wersji tego samego sprzętu, a nazwa w aplikacji bywa dokładniejsza. Jeśli twoje urządzenie działa, a nie ma go tutaj, albo odwrotnie, daj znać w [zgłoszeniu](https://github.com/Fryzmek/Sweeply/issues).

## Bez dodatkowej konfiguracji

| Źródło | Co obejmuje |
|---|---|
| **Bluetooth** | Urządzenia, które same raportują baterię do Windows (słuchawki, myszy, klawiatury, głośniki i inne). Dostępność zależy od urządzenia. |
| **PlayStation** | Kontroler DualSense przez Bluetooth, kontrolery PlayStation przez kabel USB. |
| **Xbox** | Kontrolery Xbox, poziom orientacyjny, nie dokładny procent. |
| **Laptop** | Bateria laptopa. |

## Urządzenia z odbiornikiem lub kablem USB

Odczyt idzie przez protokoły producentów. Sweeply zapisuje historię i na jej podstawie szacuje czas pracy, a podczas ładowania czas do pełna.

### SteelSeries

| Model | Typ | Połączenie |
|---|---|---|
| SteelSeries Aerox 3 Wireless Gen 2 | mysz | kabel i odbiornik / bezprzewodowo |
| SteelSeries Aerox and Prime Wireless | mysz | kabel i odbiornik / bezprzewodowo |
| SteelSeries Apex Pro TKL Wireless | klawiatura | kabel |
| SteelSeries Apex Pro Wireless | klawiatura | odbiornik / bezprzewodowo |
| SteelSeries Arctis 1 | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Arctis 7 | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Arctis 7+ | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Arctis 9 | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Arctis GameBuds | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Arctis Nova 3P/5 | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Arctis Nova 7 | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Arctis Nova Pro Omni, Nova Elite | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Arctis Nova Pro Wireless | słuchawki | odbiornik / bezprzewodowo |
| SteelSeries Rival 3 Wireless | mysz | odbiornik / bezprzewodowo |
| SteelSeries Rival 650 Wireless | mysz | kabel i odbiornik / bezprzewodowo |
| SteelSeries Rival Pro | mysz | odbiornik / bezprzewodowo |

### Logitech

| Model | Typ | Połączenie |
|---|---|---|
| Logitech (Lightspeed, Unifying, Bolt) | mysz | odbiornik / bezprzewodowo |
| Logitech G PRO | słuchawki | odbiornik / bezprzewodowo |
| Logitech G533 | słuchawki | odbiornik / bezprzewodowo |
| Logitech G535 | słuchawki | odbiornik / bezprzewodowo |
| Logitech G633, G933 | słuchawki | odbiornik / bezprzewodowo |
| Logitech G733 | słuchawki | odbiornik / bezprzewodowo |

### Razer

| Model | Typ | Połączenie |
|---|---|---|
| Razer Barracuda X Chroma | słuchawki | odbiornik / bezprzewodowo |
| Razer BlackShark V2 HyperSpeed, Kraken V4 | słuchawki | kabel i odbiornik / bezprzewodowo |
| Razer BlackShark V3 | słuchawki | odbiornik / bezprzewodowo |
| Razer mysz bezprzewodowa | mysz | odbiornik / bezprzewodowo |

### HyperX

| Model | Typ | Połączenie |
|---|---|---|
| HyperX Cloud Flight | słuchawki | odbiornik / bezprzewodowo |
| HyperX Cloud Flight 2 Wireless | słuchawki | odbiornik / bezprzewodowo |
| HyperX Cloud Flight S | słuchawki | odbiornik / bezprzewodowo |
| HyperX Cloud II Core Wireless | słuchawki | odbiornik / bezprzewodowo |
| HyperX Cloud III S Wireless | słuchawki | odbiornik / bezprzewodowo |
| HyperX Cloud III Wireless | słuchawki | odbiornik / bezprzewodowo |
| HyperX Pulsefire Dart | mysz | odbiornik / bezprzewodowo |

### Corsair

| Model | Typ | Połączenie |
|---|---|---|
| Corsair HS80 RGB, Virtuoso XT | słuchawki | kabel |
| Corsair K65 PLUS Wireless | klawiatura | odbiornik / bezprzewodowo |
| Corsair NIGHTSWORD v2 | mysz | kabel |
| Corsair SABRE v3 PRO | mysz | kabel i odbiornik / bezprzewodowo |
| Corsair Slipstream receiver | mysz | odbiornik / bezprzewodowo |
| Corsair Virtuoso SE and XT | słuchawki | odbiornik / bezprzewodowo |
| Corsair Void Wireless v2 / HS80 MAX / Virtuoso MAX | słuchawki | odbiornik / bezprzewodowo |
| Corsair Void and Virtuoso | słuchawki | odbiornik / bezprzewodowo |
| Corsair wireless keyboards | klawiatura | kabel |
| Corsair wireless mice | mysz | kabel |

## Uwagi

- **Logitech (myszy i klawiatury, HID++) i myszy Razer** to nowe wpisy z wersji 1.5, sprawdzone tylko na sztucznych ramkach, bez prawdziwego sprzętu. Uśpione urządzenie może pokazać „brak odpowiedzi" zamiast „wyłączone".
- Niektóre słuchawki mają poziom liczony z napięcia, więc procent jest przybliżony.
- Po stronie Windows urządzenie musi być połączone. Wyłączone lub uśpione pokazuje ostatni znany odczyt.
