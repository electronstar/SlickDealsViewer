# SlickdealsViewer

A dark-themed WinUI 3 app for browsing Slickdeals. On launch it reads the deals from the site with a
built-in browser (WebView2), then shows them grouped by category, with search, sorting and "new"
highlighting.

This is a personal project. It is not affiliated with or endorsed by Slickdeals.

![The app showing deals grouped by category](docs/main.png)

## What it does

Slickdeals shows deals as one long mixed feed. This app sorts them into categories so you can go straight
to what you care about.

- **Grouped by category.** Click a category button to jump to its section. The categories are keyword
  lists that you can edit.
- **Two lists.** Switch between the front page and Popular Deals.
- **Quick to scan.** Search titles, sort each section, zoom, and show only what is new.

### Search

Type in the search box to narrow every category at once. Here, `lego`:

![Searching for lego, with the search box outlined in red](docs/search.png)

### Popular Deals

![The Popular Deals list, grouped the same way](docs/popular.png)

## Using it

On launch the app loads slickdeals.net, waits for the cards and shows them grouped. To refresh deals,
close and reopen it.

Clicking a deal card opens it in your default browser.

The app reads the home page and up to five Popular Deals pages once at launch. It does not refresh on a
timer or run in the background. Slickdeals' terms prohibit access by scripts and bots without permission,
and their wording is broad. Use it for personal use only, at your own risk.

## Build and run

```powershell
dotnet build -c Release -p:Platform=x64
.\SlickdealsViewer\bin\x64\Release\net8.0-windows10.0.19041.0\win-x64\SlickdealsViewer.exe
```

Run these from the repository folder. Needs the .NET 8 SDK to build, the .NET 8 Desktop Runtime to run,
and the WebView2 Runtime (included with Windows 11).
Uses Windows App SDK 2.7.2, unpackaged.

## New only

The **New only** button shows deals that are new since last launch (i.e. refresh).

## Frontpage and Popular

The switch beside the title changes which list the sections show. **Frontpage** is the home page;
**Popular** is the site's Popular Deals list (up to five pages of 50), loaded after the front page is on
screen. Popular cards have no original price or percent off, because that list does not give one. The
app starts on Frontpage, and each list keeps its own record of what is new.

## Sorting

The sort box orders the cards inside each section: newest, most votes, or title A-Z.

## Zoom and sections

In the deals view, Ctrl + mouse wheel, Ctrl + plus/minus/0 or the buttons at the bottom right zoom from
50% to 200%; the cards re-wrap to fit. Click a section heading to collapse or expand it.

## Font

Card text follows the site's fonts, sizes, weights and colors: Inter for card text, Outfit for prices and
section headings. Both are in `SlickdealsViewer\Assets\Fonts\` with their SIL Open Font Licenses
(Inter v4.1 from github.com/rsms/inter, Outfit from github.com/Outfitio/Outfit-Fonts).

## filters.json

Next to the exe, created from `filters.default.json` on first run.

```json
{ "categories": [ { "name": "Toys", "keywords": ["LEGO", "toy"], "enabled": true } ] }
```

- A deal goes to the **first** category, in file order, with a keyword in its title. Matching ignores
  case, uses whole words and allows a plural. Everything else goes to "Other".
- `enabled: false` hides the section. Right-clicking its button writes this value back; clicking the button
  jumps to the section, showing it first if it was hidden.
- Edit, then click **Reload filters**. An invalid file is reported and the previous settings stay.

## If it stops finding deals

The card selectors are in `SlickdealsViewer\Services\PageReader.cs`. They match the site's markup as of
2026-12-12, and a redesign would break them.
