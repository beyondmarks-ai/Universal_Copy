# Universal Copy

Universal Copy is a cross-device clipboard project that lets you send selected Android text to a Windows desktop popup through Firebase Firestore.

The project contains two apps in one repository:

- **Android app:** Flutter UI plus native Android selected-text integration.
- **Windows app:** C#/.NET WPF popup with global shortcut, Firestore sync, and paste-on-click.

The current production-ready focus is **text sync**. Image, video, and file sync scaffolding exists on the Windows side through local synced folders, but Firebase Storage sync is not fully wired yet.

## What It Does

1. Select text on Android.
2. Tap **Universal Copy** from Android's text selection menu.
3. Android writes the text to Firebase Firestore in the background.
4. Windows app polls Firestore every few seconds.
5. Press **Win + Shift + U** on Windows.
6. Click a text card to paste it into the previously focused app.

## Features

- Android selected-text menu action.
- Firestore text upload using Android WorkManager.
- Windows WPF floating popup.
- Global Windows shortcut: `Win + Shift + U`.
- Paste-on-click into the previously focused Windows app.
- Header delete button to clear Firestore text items.
- Auto-start shortcut support for Windows login.
- Hidden scrollbar, compact card UI, and dark Windows clipboard-style design.

## Repository Structure

```text
.
+-- android/                         # Flutter Android project
+-- lib/                             # Flutter UI and Firebase upload service
+-- test/                            # Flutter widget tests
+-- UniversalClipboardPopup/         # Windows C#/.NET WPF app
|   +-- MainWindow.xaml              # Popup UI
|   +-- MainWindow.xaml.cs           # Hotkey, Firestore sync, paste logic
|   +-- UniversalClipboardPopup.csproj
+-- pubspec.yaml
+-- README.md
+-- LICENSE
```

## Tech Stack

**Android**

- Flutter
- Kotlin native Android activity
- Firebase Firestore
- WorkManager

**Windows**

- C#
- .NET 8
- WPF
- Firestore REST API
- Win32 global hotkey and paste integration

**Cloud**

- Firebase Firestore

## Firebase Data Model

Text entries are stored at:

```text
users/demo-user/clipboardItems/{itemId}
```

Example document:

```json
{
  "type": "text",
  "title": "Short preview text",
  "text": "Full copied text",
  "storagePath": null,
  "fileName": null,
  "mimeType": "text/plain",
  "sizeBytes": 42,
  "createdAt": "timestamp",
  "deviceId": "android",
  "deleted": false
}
```

The current demo user id is:

```text
demo-user
```

For a multi-user version, replace this with Firebase Auth user ids.

## Firebase Setup

1. Create a Firebase project.
2. Add an Android app in Firebase Console.
3. Use this package name:

```text
com.example.universal_copy_app
```

4. Download `google-services.json`.
5. Place it here:

```text
android/app/google-services.json
```

6. Enable Firestore Database.
7. For early testing only, use permissive test rules. Replace them before release.

Example temporary test rules:

```text
rules_version = '2';

service cloud.firestore {
  match /databases/{database}/documents {
    match /users/{userId}/clipboardItems/{itemId} {
      allow read, write: if true;
    }
  }
}
```

Do not ship public apps with open rules.

## Android Setup

Install dependencies:

```powershell
flutter pub get
```

Run on a device:

```powershell
flutter run
```

Build debug APK:

```powershell
flutter build apk --debug
```

APK output:

```text
build/app/outputs/flutter-apk/app-debug.apk
```

### Android Usage

1. Install the APK.
2. Select text in any app.
3. Open the text selection overflow menu if needed.
4. Tap **Universal Copy**.
5. The text is queued through WorkManager and saved to Firestore.

Android controls where third-party text actions appear. On many phones, **Universal Copy** appears under the overflow menu instead of directly beside **Copy**.

## Windows Setup

Install .NET 8 SDK:

```text
https://dotnet.microsoft.com/download
```

Build the Windows popup:

```powershell
cd "UniversalClipboardPopup"
dotnet build
```

Run:

```powershell
dotnet run
```

The Windows app reads Firebase project information from:

```text
../android/app/google-services.json
```

So keep the Android Firebase config present locally when running the desktop app.

## Windows Usage

Open popup:

```text
Win + Shift + U
```

Fallback shortcut if Windows refuses the first hotkey:

```text
Ctrl + Alt + U
```

Click a text item:

- copies it to the Windows clipboard
- returns focus to the previous app
- sends `Ctrl + V`
- hides the popup

Click the delete icon in the header:

- deletes all Firestore text entries under `users/demo-user/clipboardItems`

## Start Windows App On Login

Create a shortcut to:

```text
UniversalClipboardPopup/bin/Debug/net8.0-windows/UniversalClipboardPopup.exe
```

Place it in:

```text
%AppData%\Microsoft\Windows\Start Menu\Programs\Startup
```

This makes `Win + Shift + U` available after Windows login.

## Current Limitations

- Text sync is implemented and tested.
- Android cannot silently read every normal clipboard copy in the background on modern Android. The correct supported path is Android's selected-text action menu.
- The text menu position is controlled by Android and the device manufacturer.
- The project currently uses `demo-user`; it does not yet include user authentication.
- Firestore polling on Windows is simple REST polling, not a real-time listener.
- Image/video/file cloud sync through Firebase Storage is planned but not complete.
- A signed release APK is not configured yet.

## Planned Improvements

- Firebase Auth and per-user clipboard paths.
- Firebase Storage support for images, videos, and files.
- Android share-sheet upload for media.
- Windows local cache for downloaded files.
- Real-time Firestore listener or faster sync strategy.
- Tray icon and settings page.
- Signed Android release build.
- Windows installer or publish profile.

## Troubleshooting

### Universal Copy appears in emulator but not real phone

Try:

- uninstall old APK from the phone
- reinstall the latest APK
- set app battery mode to unrestricted
- allow background data
- confirm Google Play Services is installed and updated

### Android selected text does not save

Check Firestore:

```text
users/demo-user/clipboardItems
```

If no document appears, run from a connected phone:

```powershell
flutter run -d <device-id>
```

Then trigger **Universal Copy** and inspect logs.

### Windows shortcut does not work

Make sure `UniversalClipboardPopup.exe` is running.

If it is not running, start it:

```powershell
cd "UniversalClipboardPopup"
dotnet run
```

### Windows popup shows no text

Check:

- `android/app/google-services.json` exists
- Firestore has documents under `users/demo-user/clipboardItems`
- documents have `type = text`
- documents have `deleted = false`
- Firestore rules allow read access

## GitHub Notes

Do not commit Firebase credentials/config files.

Ignored by `.gitignore`:

```text
android/app/google-services.json
lib/firebase_options.dart
UniversalClipboardPopup/bin/
UniversalClipboardPopup/obj/
build/
.dart_tool/
```

Before pushing:

```powershell
flutter analyze
dotnet build "UniversalClipboardPopup"
```

## License

This project is licensed under the MIT License. See [LICENSE](LICENSE).

<!-- beyond-marks-credit:start -->
---
### Built by Beyond Marks AI Academy

Developed by **Rakesh Kumar** at [Beyond Marks AI Academy](https://beyondmarks.ai).
<!-- beyond-marks-credit:end -->
