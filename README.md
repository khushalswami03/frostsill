# Frostsill

Created by **KKS**.

Interactive winter weather for the Windows 11 desktop. Snow settles on your windows and taskbar, toys live on your screen, and the whole thing can be paused from the tray.

> This is an early preview. There is no download yet, so you need to build it yourself.

## What it does

- **Weather:** snow, rain, storms, leaves, petals and more, at three strengths, with wind
- **Snow that settles:** drifts build up on smaller windows and above the taskbar, even while you work. You can brush them off, and a snow machine clears them once they are as tall as it is
- **Toys:** twelve windowsill toys to click, throw, resize or drag to another display, including a seal that peeks through the ice, a hedgehog that curls up, and curling stones that knock each other along
- **Snowballs and a snowman:** choose Snowball (or hold Ctrl+Alt) and drag over settled snow to roll a ball, then throw it or put it down. Put one ball on another to build a snowman, and add more to make him grow
- **Animals:** a dog, cat, penguin, duck and sheep that walk on top of the snow, notice your pointer, nap, and bark, meow, honk, quack or baa when you click them
- **Wallpapers:** ten scenes drawn by the app and two AI-generated pictures, or your own pictures
- **Scenes:** pixel-art decorations and strings of lights that you arrange yourself
- **Moods:** save your favorite weather, wind and sound settings together

Click the snowflake near the clock to open the controls. If you can't see it, look under the up arrow in the system tray.

## Build and run

You need Windows 11 and the .NET SDK version in [windows/global.json](windows/global.json).

```powershell
cd windows
dotnet run --configuration Release --project Frostsill.Windows
```

To make a folder you can copy to another PC:

```powershell
cd windows
dotnet publish Frostsill.Windows -c Release -r win-x64 --self-contained true -o ../build/frostsill-x64
Copy-Item ../LICENSE ../build/frostsill-x64/LICENSE.txt
```

Open `Frostsill.exe` in that folder. Everything it needs is in `App`, so keep the two together.

Use `win-arm64` for Windows on Arm. Include `LICENSE.txt` whenever you share a build.

## Test

```powershell
cd windows
dotnet run --configuration Release --project Frostsill.Core.Tests
dotnet run --configuration Release --project Frostsill.Windows.Tests
```

Add `-- --live` to the second test command to include checks that draw on your desktop.

## Installers

The scripts in `windows/installer` need PowerShell 7 in an administrator window.

- `package-setup.ps1` builds a setup file for each processor type. It needs NSIS 3.13.
- `package.ps1` builds an MSIX package. It needs the Windows SDK. Without a signing certificate, the result is only useful for checking the package layout.

Setup files are not signed, so Windows may warn people who download them.

## Updates and privacy

This version never checks for updates. To turn that on, add your own addresses at the top of `windows/Frostsill.Windows/Shell/PackageUpdater.cs`.

Settings, toys, scenes and logs stay on your PC in `%LOCALAPPDATA%\Frostsill`.

## License

MIT. See [LICENSE](LICENSE). Based in part on the open-source project [Snowy](https://github.com/soloiaros/snowy-mac). More in [CREDITS.md](CREDITS.md).
