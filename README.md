# SortMe!

A code mod for [Meitou](https://github.com/VlcekM/MeitouClient), the open reimplementation of Kenshi's engine. It does nothing in the original game.

SortMe! sorts the trader window's stock into sections, with tabs, a search box and a config window.

## Features

- Sections: Weapons, Crossbows, Armour, Limbs, Blueprints, Production, Research, Medical and Other
- Tabs with an item count on each; drag tabs to reorder
- Search box: every word typed must be in the item's name
- Class headers (Katanas, Sabres, head, chest...) and model headers (Nodachi, Katana...)
- Stacks duplicates (same model and grade) into one cell with a count
- Sort by value
- Best grade first, or worst first
- Crossbows can go in Weapons or get their own section
- Backpacks can get their own section or go in Other
- Only show the highest grade of each model, with the option to show all copies of it
- Sorting and tabs can each be switched off
- Config window with toggles for all of the above
- UIs for both the Meitou and Faithful interface styles

## Install

Subscribe on the Steam Workshop, or copy the built `SortMe` folder (`SortMe.dll`, `meitou.json`, `SortMe.mod`) into `Kenshi/mods/`. Requires Meitou 0.30.x.

## Build

Needs the .NET SDK and the `Meitou.References` NuGet package (version in `Directory.Build.props`). `dotnet build` copies the result into `Kenshi/mods/SortMe` if the Kenshi folder is found (set `KENSHI_PATH` otherwise).

## Notes

Not heavily tested: please report bugs as issues. If you want to use this mod as part of a compilation, feel free to, with a credit.
