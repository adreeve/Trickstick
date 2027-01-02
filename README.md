# Trickstick

Unofficial documentation, a Windows app and an Android app for the Trickstick, the LED light wand by Electricks that was funded on Kickstarter in 2016. The original phone app is no longer maintained, so this project lets owners keep using their wands.

This project is not connected with Electricks. Everything here was worked out by studying the original Android app and testing one real Trickstick. Yours may behave differently.

## What's here

- [USER_GUIDE.md](USER_GUIDE.md): how to use the wand, for owners
- [PROTOCOL.md](PROTOCOL.md): the Bluetooth protocol and picture format, for developers
- [TrickstickLoader.exe](https://github.com/adreeve/Trickstick/raw/main/TrickstickLoader.exe): the Windows app, ready to run
- [app](app): source code for Trickstick Loader, the Windows app
- [android](android): source code for the Android app

## Trickstick Loader for Windows

The app finds nearby Tricksticks, sends pictures to them and changes their settings. It can also read pictures back from the wand, but that feature is experimental and the results are not perfect.

You need Windows 10 version 2004 or later and a Bluetooth adapter that supports Bluetooth LE.

[Download TrickstickLoader.exe](https://github.com/adreeve/Trickstick/raw/main/TrickstickLoader.exe) (about 58 MB) and run it. There is nothing to install. Windows may warn you that it doesn't recognize the app, because the file isn't signed.

### Building it yourself

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and run this from the `app` folder:

```
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

The finished program is `app\publish\TrickstickLoader.exe`.

## Trickstick Loader for Android

The Android app finds nearby Tricksticks, sends pictures to them and changes their settings. You can choose a picture in the app, or share one to it from your gallery. It can't read pictures back from the wand.

You need Android 12 or later. Sending pictures has been tested on one phone, a moto g stylus 2025 with Android 16.

There is no ready-to-install download yet, so for now you have to build the app yourself.

### Building the Android app

1. Install [Android Studio](https://developer.android.com/studio) and open the `android` folder in it. Let it download anything it asks for.
2. In Android Studio's terminal, run `.\gradlew.bat assembleRelease` on Windows, or `./gradlew assembleRelease` on Mac or Linux.
3. Copy `android/app/build/outputs/apk/release/app-release.apk` to your phone and open it to install.

The app is signed with a test key that belongs to your computer. To update it later, build it on the same computer, or uninstall the old copy first.
