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

## Files

- `black-cat.js`: the author's skeleton, skin and clips. Do not edit.
- `cat.js`, `faces.js`: our poses and faces, shared by both systems.
- `*.swift`: the macOS app.

## Credits

The cat is by bitan paul ([@bitan_builds](https://x.com/bitan_builds/status/2136065279038029899)), used with permission. Ask the author before you share this app or its art.
