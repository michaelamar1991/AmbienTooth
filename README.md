<p align="center"><img src="docs/icon.png" width="96" height="96" alt="AmbienTooth icon"></p>

# AmbienTooth

**Turn your Windows display into ambient lighting for up to four Bluetooth RGB lights.**

AmbienTooth samples screen colors locally and sends them to compatible Bluetooth LE strips or bulbs. Give every light the same color, assign left and right zones, or use four separate corners. Minimize to the notification tray and leave sync running.

![AmbienTooth dashboard design preview with four example lights](docs/dashboard.png)

*Design preview. Device names and addresses in the image are fictional.*

## Get started

1. On Windows 10 (build 19041+) or Windows 11 x64 with Bluetooth LE, [build the portable app](#build-and-verify), then open **AmbienTooth.exe** from the publish folder. GitHub’s source ZIP does not include the executable.
2. Choose a display. **Preview only** lets you check sampling without sending anything over Bluetooth.
3. Turn on your lights, close their phone apps if they hold the Bluetooth connections, then select **Scan**. Use **Find more** for devices without a recognizable name.
4. Choose and **Test** each light to confirm the teal test color, then select **Start sync**. Use **Save & enable startup** while stopped if you want it to start syncing at Windows sign-in.

## Screen zones

| Color mapping | Light 1 | Light 2 | Light 3 | Light 4 |
| --- | --- | --- | --- | --- |
| Same color | Screen | Screen | Screen | Screen |
| Left / right | Left | Right | Left | Right |
| Four corners | Top left | Top right | Bottom left | Bottom right |

Choose a different controller for each light. Only Light 1 is required. Leave unused slots blank; the remaining lights keep their assigned zones. Four simultaneous connections depend on the Bluetooth adapter and controllers. If a four-light setup is unstable, test two first and add the others one at a time.

## Supported controllers

| Profile | GATT service → RGB write characteristic | Notes |
| --- | --- | --- |
| Lotus Lantern / ELK | FFF0 → FFF3 | Standard and legacy frame variants |
| HiLighting L7161-style | Nordic UART service → RX characteristic | Model-specific RGB framing; not all HiLighting-branded hardware |
| Triones-style RGB/RGBW | FFD5 → FFD9 | RGB channel only |
| LEDBlue / LEDBLE-style | FFE5 → FFE9 | Controllers using the documented Triones-style RGB frame |

Bluetooth LE is the transport; RGB commands are not universal. The name is a discovery hint, not proof of compatibility. A controller using a different protocol, Bluetooth Classic, Wi-Fi, or a proprietary integration is not supported by this build. Expanded discovery can find other nearby BLE peripherals, but it does **not** write to them automatically. For an unidentified light, manually choose a matching documented profile and approve the teal color test before syncing it. AmbienTooth sends one RGB value per controller, not individual LED values. Turn on the bulb/strip if needed; the app does not send power commands.

## Recovery and tray behavior

A screen saver or temporary capture failure holds the last color. AmbienTooth retries the selected display every 500 ms and resumes when Windows returns a fresh frame. The app never substitutes another monitor or treats a valid black frame as an error.

Each light has its own connection and retry loop. A transient Bluetooth error disposes the stale connection, then retries the **same** saved address at 1, 2, 4, 8, then 15-second intervals until it recovers or you select **Stop**. The other lights can continue syncing. Reconnected devices get the latest sampled color, not queued stale frames. Hover over the light-status line for the last Bluetooth error. If Windows no longer advertises the same address for a light, rescan and test it again.

![Design preview illustrating three lights syncing while one retries](docs/recovery.png)

Click the tray icon (under **^** if hidden) to restore the window, or launch the same EXE again. **Stop** leaves the last color on the lights. Closing the window or selecting **Exit** quits.

## Build and verify

Requires the .NET 10 SDK and Windows target packages from NuGet. From the repository root:

```sh
dotnet run --project Source/Tests/Tests.csproj -c Release
dotnet publish Source/App/App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

The platform-independent tests exercise capture recovery, stale Bluetooth handles, backoff, latest-frame behavior, RGB frames, and existing startup profiles. For a real Windows smoke test, start sync, minimize, power-cycle just one light, and verify the others keep working and the first catches up automatically. Repeat after dismissing the actual Windows screen saver. New controller profiles are based on the documented wire formats and need physical verification on each model.

The app does not save screenshots, record video, phone home, or send your screen pixels to a service. The light receives RGB commands only. Exclusive fullscreen, protected playback, and HDR may affect screen sampling. The portable executable is unsigned.

## Protocol references

- [Lotus Lantern protocol notes](https://github.com/Rxflex/LotusLantern/blob/main/docs/PROTOCOL.md)
- [HiLighting L7161 integration](https://github.com/8none1/hilighting_homeassistant)
- [Triones RGBW protocol](https://gitlab.com/madhead/saberlight/-/blob/master/protocols/Triones/protocol.md)
- [LEDBlue and other LED BLE profiles](https://github.com/Bluetooth-Devices/led-ble)
