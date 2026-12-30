---
name: install-plainsong
description: Install, update, set up or remove the Plainsong theme and add-on for MusicBee on this Windows PC. Use when someone wants Plainsong, this MusicBee theme, or its mixes, moods, pins or yearly recap set up.
---

# Install Plainsong for MusicBee

Needs a Windows PC with MusicBee installed, and a way to run commands on that PC.

1. **Say what will happen and get a yes.** Five files are copied into MusicBee's data folder: one add-on, one theme and three layouts. Nothing goes online, and no music, tags, playlists or settings are changed.
2. **Ask the person to close MusicBee.** Do not close it for them, because music may be playing.
3. **Run the installer** from the root of this repository. The person can also double-click `Install Plainsong.cmd`, which does the same:
   ```
   powershell -ExecutionPolicy Bypass -File install.ps1
   ```
   | Exit code | Meaning | What to do |
   | --- | --- | --- |
   | 0 | Installed | Go to step 4 |
   | 2 | MusicBee is still open | Ask them to close it, then run again |
   | 3 | Data folder not found | Ask where MusicBee is installed. For a portable copy, pass `-DataFolder` with its `AppData` folder |
   | 4 | More than one data folder | Show the list and ask which one they use |
   | 5 | A file is missing | Download the repository again |
4. **Help them switch it on in MusicBee.** These steps happen inside the app:
   - Theme: menu at the top left, Select Skin, Plainsong.
   - Panel: layout button beside the search box, Arrange Panels. Drag **plainsong** from the list to "right main panel" and save.
   - Now Playing tab, optional: layout button, Main Panel, Theater Mode, Plainsong Now Playing.
   - Small window, optional: menu, Switch to Compact Player. Then menu, Customise Panel, theater skin, Plainsong Cover or Plainsong Plain.
   - Cross button, optional: menu, Edit, Preferences, Plugins, Plainsong, tick "Clicking the cross hides MusicBee in the tray". If two MusicBee icons show by the clock, untick "always show tray icon" under General.
5. **Check it.** The panel should show "For you" and "My picks". If it is blank, read the last lines of `ErrorLog.dat` in the data folder and look for "Plainsong".

To remove it, close MusicBee and run `install.ps1 -Uninstall`. The person's pins, moods and history stay in the `Plainsong` folder unless they ask for that to be deleted.

If you cannot run commands on their PC, give them the "Install by hand" steps from README.md.
