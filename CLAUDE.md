# Plainsong for MusicBee

A MusicBee theme, three layouts and a C# add-on.

- To install, update or remove it, follow `.claude/skills/install-plainsong/SKILL.md`. Tell the person what will change and wait for a yes first.
- To change the colours, edit `<variables>` in `theme/Plainsong.xml`. The add-on's own colours are at the top of `Board` in `src/Plainsong.cs`, and the layouts in `layouts` use the same coral, `242,139,122`.
- To change the add-on, edit `src` and rebuild with the command in README.md. Build against the .NET Framework reference assemblies, not Mono's own: Mono has methods that Windows does not, and they fail only when MusicBee loads the file.
- MusicBee calls `OnDockablePanelCreated` from a worker thread at startup, so controls must be made on the panel's own thread.
- Keep it light and offline: no network code, no timers except the one in `src/Tray.cs` that runs only while MusicBee is hidden, and never write to music files, tags or saved playlists.
- `src/Tray.cs` catches only a real mouse click on the cross. Exit in the menu, Alt+F4, Windows shutting down and MusicBee's updates must always close MusicBee. It is off until the person turns it on.
- Keep the Cheetah DNA comments at the top of the theme. Its author asks for them to stay.
