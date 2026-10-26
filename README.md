# PeripheralHub

A Windows tray app for configuring peripherals, starting with the **Womier Q61 V2** keyboard (an ANSI 65% board with 66 keys and a volume knob). The interface uses the Windows 11 Fluent design system ([WPF-UI](https://github.com/lepoco/wpfui)), with a Mica backdrop and a light/dark theme that follows Windows.

## Features

- **Tray battery indicator.** The tray icon shows the battery percentage as a number, with a charge bar underneath. It matches the taskbar's light or dark theme and is drawn at the taskbar's display scale. The bar is green, amber or red by level, and blue while charging. Right-click the icon for shortcuts to each page.
- **Low-battery alert** at a threshold you choose (10–30%).
- **Lighting:** effect (46 plus off), brightness, speed and color (presets, hue and saturation). Changes preview live. *Save* keeps them after power-off.
- **Your own names for effects and layers.** VIA only reports effects by number. Under *Name effects*, selecting a row previews that effect on the keyboard; Enter saves the name and moves to the next effect. Layers default to Windows / Mac / Windows Fn / Mac Fn and can be renamed from the Keymap page. Layer keys then mention the named layer. Names are saved per device in settings, and a blank name restores the default.
- **Keymap editor:**
  - **Layers:** remap any key on all 4 layers, plus the knob's press, turn-right and turn-left actions.
  - **Picker:** keycodes are grouped into categories and searchable. They include layer keys, macros, media and lighting keys, and Womier's own wireless keys.
  - **Saving:** changes are written to the keyboard immediately. Undo, and Restore defaults (after a confirmation), are available.
  - **Safety:** the app asks before you overwrite your only Fn key.
- **Macro editor:**
  - **Slots:** 16 macros, each made of steps: type text, press a key, hold, release, and wait.
  - **Recording:** turns what you type into steps.
  - **Storage:** a meter shows how much of the 322-byte store is used. Steps the app doesn't recognise are kept unchanged.
- **Start with Windows** in the tray, using the per-user Run key.

## What works over each connection

| Connection | Battery | Lighting / keys / macros |
|---|---|---|
| USB-C (wired mode) | Charging; shows last reading | Full control via VIA |
| Bluetooth | Live, from the BLE Battery Service | — |
| 2.4GHz dongle | Last reading only | — (dongle doesn't forward VIA) |

Everything saved over USB-C is stored on the keyboard, so it applies in every mode.

## Device facts (probed on this keyboard)

- **USB-C:** VID `36B0`, PID `30CD`. Runs QMK with VIA protocol 12 and has a 6×16 matrix. It has 4 layers: Windows and Mac base layers, each with an Fn layer. Other details:
  - 16 macros in a 322-byte buffer.
  - One encoder (the knob).
  - RGB Matrix lighting with 46 effects.
  - Lighting keycodes use the older `0x782x` set.
  - Womier's custom keycodes are `0x7E00`–`0x7E0D`.
- **Firmware quirks:**
  - **Brightness:** VIA brightness writes are capped at 180 but reads are scaled to 255, so the profile pre-scales writes.
  - **Matrix wiring:** Esc sits alone in matrix row 0, and the right-hand column is wired one matrix row below where it sits physically. The profile therefore defines the physical layout instead of guessing it.
- **2.4GHz dongle:** VID `36B0`, PID `3002`. Its VIA interface never replies. It also has an undocumented vendor channel (usage page `FF00`).
- **Bluetooth LE:** advertises as `womierQ61-BT<slot>` and provides the standard Battery Service `0x180F`.

## Layout

- `src/PeripheralHub.Core`: device profiles and connection detection, the Bluetooth battery reader, and the VIA client. The VIA client covers lighting, keymap, encoders and macros, plus matrix detection, the keycode catalog and the macro encoder/decoder.
- `src/PeripheralHub.App`: the WPF-UI app, with a view model per page and the tray icon.
- `src/PeripheralHub.Cli`: `phub`, a command-line tool that uses the same Core code.

For keyboards without a defined layout, the app detects the matrix size by comparing VIA's per-key reads with its bulk keymap reads. It then builds a layout from the default keycodes.

## Build and run

Requires the .NET 10 SDK.

```
dotnet build PeripheralHub.slnx
src\PeripheralHub.App\bin\Debug\net10.0-windows10.0.19041.0\PeripheralHub.exe
```

CLI (wired mode for everything except `status`):

```
phub status
phub rgb get | effects | set <brightness|effect|speed|color> <value> | save
phub keymap      # detect the matrix and print every layer
phub macros      # print stored macros
```
