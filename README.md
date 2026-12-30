# Trickstick

Unofficial documentation and a Windows app for the Trickstick, the LED light wand by Electricks that was funded on Kickstarter in 2016. The original phone app is no longer maintained, so this project lets owners keep using their wands.

This project is not connected with Electricks. Everything here was worked out by studying the original Android app and testing one real Trickstick. Yours may behave differently.

## What's here

- [USER_GUIDE.md](USER_GUIDE.md): how to use the wand, for owners
- [PROTOCOL.md](PROTOCOL.md): the Bluetooth protocol and picture format, for developers
- [TrickstickLoader.exe](https://github.com/adreeve/Trickstick/raw/main/TrickstickLoader.exe): the Windows app, ready to run
- [app](app): source code for Trickstick Loader, the Windows app

## Trickstick Loader

The app finds nearby Tricksticks, sends pictures to them and changes their settings. It can also read pictures back from the wand, but that feature is experimental and the results are not perfect.

You need Windows 10 version 2004 or later and a Bluetooth adapter that supports Bluetooth LE.

[Download TrickstickLoader.exe](https://github.com/adreeve/Trickstick/raw/main/TrickstickLoader.exe) (about 58 MB) and run it. There is nothing to install. Windows may warn you that it doesn't recognize the app, because the file isn't signed.

### Building it yourself

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and run this from the `app` folder:

```
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

The finished program is `app\publish\TrickstickLoader.exe`.
