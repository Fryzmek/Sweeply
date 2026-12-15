# Supported devices in Device batteries

Devices whose battery level Sweeply can read (a **Plus** feature). [Back to README](../README.en.md) · [Polski](SUPPORTED_DEVICES.md)

One row can cover several models or revisions of the same hardware, and the name shown in the app may be more specific. If your device works and is not listed here, or the other way around, please open an [issue](https://github.com/Fryzmek/Sweeply/issues).

## No extra setup

| Source | What it covers |
|---|---|
| **Bluetooth** | Devices that report their battery to Windows themselves (headsets, mice, keyboards, speakers and more). Availability depends on the device. |
| **PlayStation** | DualSense over Bluetooth, PlayStation controllers over a USB cable. |
| **Xbox** | Xbox controllers, approximate level, not an exact percentage. |
| **Laptop** | The laptop battery. |

## Devices with a USB receiver or cable

Readings use the manufacturers' protocols. Sweeply keeps a history and uses it to estimate remaining time, and time to full while charging.

### SteelSeries

| Model | Type | Connection |
|---|---|---|
| SteelSeries Aerox 3 Wireless Gen 2 | mouse | wired and receiver / wireless |
| SteelSeries Aerox and Prime Wireless | mouse | wired and receiver / wireless |
| SteelSeries Apex Pro TKL Wireless | keyboard | wired |
| SteelSeries Apex Pro Wireless | keyboard | receiver / wireless |
| SteelSeries Arctis 1 | headset | receiver / wireless |
| SteelSeries Arctis 7 | headset | receiver / wireless |
| SteelSeries Arctis 7+ | headset | receiver / wireless |
| SteelSeries Arctis 9 | headset | receiver / wireless |
| SteelSeries Arctis GameBuds | headset | receiver / wireless |
| SteelSeries Arctis Nova 3P/5 | headset | receiver / wireless |
| SteelSeries Arctis Nova 7 | headset | receiver / wireless |
| SteelSeries Arctis Nova Pro Omni, Nova Elite | headset | receiver / wireless |
| SteelSeries Arctis Nova Pro Wireless | headset | receiver / wireless |
| SteelSeries Rival 3 Wireless | mouse | receiver / wireless |
| SteelSeries Rival 650 Wireless | mouse | wired and receiver / wireless |
| SteelSeries Rival Pro | mouse | receiver / wireless |

### Logitech

| Model | Type | Connection |
|---|---|---|
| Logitech (Lightspeed, Unifying, Bolt) | mouse | receiver / wireless |
| Logitech G PRO | headset | receiver / wireless |
| Logitech G533 | headset | receiver / wireless |
| Logitech G535 | headset | receiver / wireless |
| Logitech G633, G933 | headset | receiver / wireless |
| Logitech G733 | headset | receiver / wireless |

### Razer

| Model | Type | Connection |
|---|---|---|
| Razer Barracuda X Chroma | headset | receiver / wireless |
| Razer BlackShark V2 HyperSpeed, Kraken V4 | headset | wired and receiver / wireless |
| Razer BlackShark V3 | headset | receiver / wireless |
| Razer mysz bezprzewodowa | mouse | receiver / wireless |

### HyperX

| Model | Type | Connection |
|---|---|---|
| HyperX Cloud Flight | headset | receiver / wireless |
| HyperX Cloud Flight 2 Wireless | headset | receiver / wireless |
| HyperX Cloud Flight S | headset | receiver / wireless |
| HyperX Cloud II Core Wireless | headset | receiver / wireless |
| HyperX Cloud III S Wireless | headset | receiver / wireless |
| HyperX Cloud III Wireless | headset | receiver / wireless |
| HyperX Pulsefire Dart | mouse | receiver / wireless |

### Corsair

| Model | Type | Connection |
|---|---|---|
| Corsair HS80 RGB, Virtuoso XT | headset | wired |
| Corsair K65 PLUS Wireless | keyboard | receiver / wireless |
| Corsair NIGHTSWORD v2 | mouse | wired |
| Corsair SABRE v3 PRO | mouse | wired and receiver / wireless |
| Corsair Slipstream receiver | mouse | receiver / wireless |
| Corsair Virtuoso SE and XT | headset | receiver / wireless |
| Corsair Void Wireless v2 / HS80 MAX / Virtuoso MAX | headset | receiver / wireless |
| Corsair Void and Virtuoso | headset | receiver / wireless |
| Corsair wireless keyboards | keyboard | wired |
| Corsair wireless mice | mouse | wired |

## Notes

- **Logitech (mice and keyboards, HID++) and Razer mice** are new in 1.5 and have only been tested on synthetic frames, not on real hardware. A sleeping device may show "no response" instead of "off".
- Some headsets report voltage, so the percentage is approximate.
- The device must be connected to Windows. An off or sleeping device shows its last known reading.
