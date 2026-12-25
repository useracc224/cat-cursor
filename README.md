# Cat Cursor

A black cat that follows the real pointer around the screen, or plays on its own. It lives in the menu bar (macOS) or the tray (Windows).

- **Theo chuột**: runs after the pointer, sits beside it, bats at clicks, pulls window edges along with you and carries files you drag.
- **Tự đi chơi**: ignores the pointer, wanders, plays with toys and shows how it feels. Pick it up by the neck and put it down anywhere.

## Download

- **[Windows 10 / 11 (64-bit)](https://github.com/useracc224/cat-cursor/releases/latest/download/CatCursor.exe)**: open it, there is nothing to install. Windows warns the first time: choose "More info", then "Run anyway". The cat's icon is in the tray, perhaps behind the arrow.
- **[macOS 14 or later (Apple and Intel)](https://github.com/useracc224/cat-cursor/releases/latest/download/CatCursor.dmg)**: drag the cat to Applications and open it. macOS blocks it the first time: open System Settings, Privacy & Security, and choose "Open Anyway".

The warnings appear because the programs are not signed with a paid certificate.

## Build

On a Mac, with the Xcode command line tools (ends with the self-test):

```sh
./build.sh
open "Cat Cursor.app"
```

On Windows, with the .NET 10 SDK:

```sh
dotnet publish win/CatCursor.csproj -c Release -o out
```

GitHub builds and tests both on every push. On Windows it also tries the real app with a simulated mouse (`win/try.ps1`) and attaches the pictures to the run.

To release a new version, push a tag. The links above then give the new files:

```sh
git tag v1.0.2 && git push origin v1.0.2
```

Known limits on Windows: every screen uses the scaling of the main one, and only files dragged from Explorer or the desktop are carried.

## Files

- `black-cat.js`: the author's skeleton, skin and clips. Do not edit.
- `cat.js`, `faces.js`: our poses and faces, shared by both systems.
- `*.swift`: the macOS app.
- `win/`: the Windows app. `Brain.cs`, `Toys.cs` and the marks in `Cat.cs` follow their Swift versions line by line, so change both together.

## Credits

The cat is by bitan paul ([@bitan_builds](https://x.com/bitan_builds/status/2136065279038029899)), used with permission. Ask the author before you share this app or its art.
