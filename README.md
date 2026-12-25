# Cat Cursor

A black cat that follows the real pointer around the screen, or plays on its own. It lives in the menu bar (macOS) or the tray (Windows).

- **Theo chuột**: runs after the pointer, sits beside it, bats at clicks, pulls window edges along with you and carries files you drag.
- **Tự đi chơi**: ignores the pointer, wanders, plays with toys and shows how it feels. Pick it up by the neck and put it down anywhere.

## macOS

```sh
./build.sh
open "Cat Cursor.app"
```

Needs the Xcode command line tools. The build ends with the self-test (`--selftest`).

## Windows

Download `CatCursor.exe` from the releases page and start it. It needs Windows 10 or 11 (64-bit) and nothing else. The file is not signed, so Windows warns the first time: choose "More info", then "Run anyway". The cat's icon is in the tray, perhaps behind the arrow.

To build it, with the .NET 10 SDK:

```sh
dotnet publish win/CatCursor.csproj -c Release -o out
```

GitHub builds it on every push, runs the self-test and tries the real app with a simulated mouse (`win/try.ps1`); the pictures are attached to the run. Pushing a tag such as `v1.0.1` also puts the program on the releases page.

Known limits: every screen uses the scaling of the main one, and only files dragged from Explorer or the desktop are carried.

## Files

- `black-cat.js`: the author's skeleton, skin and clips. Do not edit.
- `cat.js`, `faces.js`: our poses and faces, shared by both systems.
- `*.swift`: the macOS app.
- `win/`: the Windows app. `Brain.cs`, `Toys.cs` and the marks in `Cat.cs` follow their Swift versions line by line, so change both together.

## Credits

The cat is by bitan paul ([@bitan_builds](https://x.com/bitan_builds/status/2136065279038029899)), used with permission. Ask the author before you share this app or its art.
