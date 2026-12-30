# Android PC

A Windows desktop launcher for Android TV 14. Run a dedicated Android Virtual Device in the background and use a clean, resizable TV window with no emulator toolbar. The launcher and TV window are both named **Android PC**. The interface is available in English and Russian.

![Android PC launcher](docs/launcher.png)

## Install on Windows x64

1. Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and [Android Studio](https://developer.android.com/studio). Use Windows 10 build 19041 or newer with hardware virtualization enabled.
2. In Android Studio open **SDK Manager → SDK Tools**. Install **Android Emulator**, **Android SDK Platform-Tools** and **Android SDK Command-line Tools (latest)**.
3. In **SDK Platforms**, select **Show Package Details**, expand Android 14 (API 34) and install **Android TV Intel x86 Atom System Image**. The package ID is `system-images;android-34;android-tv;x86`. Alternatively use the command below if you installed the SDK in the default location. Review any licensing prompt from the SDK manager.
4. Clone this repo and run the setup script from its root. The script downloads scrcpy 5.2 for Windows x64, checks its SHA-256 against the pinned release digest and builds the launcher.
5. Open **Android PC.exe**. Select **Start TV**. The first boot may take several minutes. Use **Stop TV** before changing the virtual hardware.

```powershell
& "$env:LOCALAPPDATA\Android\Sdk\cmdline-tools\latest\bin\sdkmanager.bat" "emulator" "platform-tools" "system-images;android-34;android-tv;x86"
git clone https://github.com/Blyzniuk23/Android-PC.git
Set-Location Android-PC
.\setup.ps1
& ".\Android PC.exe"
```

To open TV directly, use `& ".\Android PC.exe" --start`. To rebuild after editing the source, close the launcher and run `.\build.ps1`. The build targets the Windows x64 .NET 8 Desktop Runtime. The executable uses an external SDK and the scrcpy distribution in `tools/scrcpy`.

## Using the TV

**Display & audio → Resolution** defaults to the primary Windows display's pixel dimensions. Choose **Custom**, enter the width and height in pixels, then press **Apply** or Enter. **Frame rate → Unlimited** omits the scrcpy capture limit. You can also choose a preset or enter a custom FPS target. Stop and start TV to apply changes.

Android PC requests the monitor refresh rate for an uncapped session. On wide screens it can rotate the virtual display to avoid the Android TV interface's default width restriction. If Android returns a different size, the launcher shows the actual size. Available modes depend on the emulator, graphics hardware and video encoder. Refresh rate is not a guarantee of game or stream FPS.

At startup the launcher resets any saved rotation and checks for a visible frame before opening the TV window. This check uses a temporary screenshot in memory on your PC. It never saves or uploads the image. If a wide display stays black, Android PC retries with Android TV's default dimensions for that session. Your saved resolution stays unchanged.

| Action | Input |
| --- | --- |
| Show launcher / return to TV | Ctrl + M while one of the two windows is active |
| Full screen | F11 or Left Alt + F |
| Navigate / select | Arrow keys / Enter |
| Back | Right mouse button or Left Alt + B |
| Home | Middle mouse button or Left Alt + H |
| Volume | Left Alt + Up / Down |
| Release a captured HID mouse | Left Alt |
| Use the virtual remote | Ctrl + M → Remote |

Closing the TV window leaves the virtual device running. **Open TV** reconnects to it. **Stop TV** and closing the launcher shut down the virtual device. The launcher checks the emulator serial and profile name before sending shutdown commands.

### Mouse and keyboard

1. Start with **Controls → Mouse → Touch** and **Keyboard → Standard**. Click to select and drag to scroll.
2. For apps that expect physical input, switch either device to **HID** and restart TV. Set the physical keyboard layout in Android if needed.
3. Some TV apps only accept directional keys. Use arrows and Enter or the built-in remote. App-specific mouse support varies.

### Gamepads and Bluetooth remotes

1. Connect a USB device or receiver directly to the PC. For wireless accessories, turn on Bluetooth in Windows and put the device in pairing mode following its manual.
2. Open **Bluetooth → Scan**. Select a named accessory and click **Pair**. Confirm the pairing prompt in Windows. If Windows requires a PIN or another pairing flow, use **Windows settings → Add device → Bluetooth**.
3. For gamepads, enable **Controls → Gamepad**, restart TV, focus the TV window and try the D-pad in a compatible game. The input path uses SDL and Android UHID. You can test the Windows controller first with `joy.cpl`.
4. For remotes, use a keyboard-compatible HID mode with arrows, Enter and Back. For IR remotes you need a PC-compatible receiver. Proprietary protocols, voice buttons and remote microphones are device-dependent.

Pairing uses the Windows radio. Android receives forwarded input, not direct access to the physical Bluetooth adapter. Paired devices may be disconnected. Bluetooth speakers and headsets use the Windows sound device selected below.

### Microphone and audio

1. In **Display & audio → Windows audio devices → Choose**, select your default recording and playback devices. Test the input level in Windows.
2. Enable **PC microphone** and restart TV. This opts into the emulator's host audio input and disables Quick Boot. TV sound uses the emulator directly to avoid duplicate playback.
3. Allow microphone access in the Android app that needs it. Turning the switch off and restarting TV disables host microphone input. The launcher does not save recordings.

## Local configuration

Copy `.env.example` to `.env` next to the executable if needed. Setup does this automatically. Leave paths blank for the defaults. No API key, personal token or GitHub sign-in is needed to use the app.

| Key | Default |
| --- | --- |
| ANDROID_SDK_ROOT | Windows SDK environment setting, otherwise %LOCALAPPDATA%\Android\Sdk |
| SCRCPY_PATH | tools\scrcpy\scrcpy.exe next to the launcher |
| ANDROID_PC_PORT | 5582, an even emulator console port |

The app creates or reuses **Android_PC** under `%USERPROFILE%\.android\avd`. It updates the hardware settings of that profile and keeps a config.ini.bak file. Do not open the same AVD in Android Studio while running Android PC. If a quick boot hangs, turn it off and start again. If a device is offline, check **System → Local data → session.log**. Logs and settings stay in `%LOCALAPPDATA%\AndroidPC`. Review logs before sharing them.

## Components

The launcher is written in C# and WPF. It uses the [Android Emulator](https://developer.android.com/studio/run/emulator), [scrcpy](https://github.com/Genymobile/scrcpy/releases/tag/v5.2) and the [Windows device enumeration API](https://learn.microsoft.com/en-us/windows/uwp/devices-sensors/pair-devices). IBM Plex Mono is included under the [SIL Open Font License](launcher/OFL.txt). Android system images, SDK tools, scrcpy binaries, device data and private configuration are excluded from Git.

Android PC is an independent desktop project. It does not include a custom emulator engine or a modified Android system image.
