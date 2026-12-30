# Plainsong for MusicBee

A quiet black theme with one soft coral accent, and a small add-on that brings some of the best ideas from streaming apps to your own music. Everything works offline.

![The Plainsong panel: For you and My picks](images/panel.png)

The pictures here use made-up songs.

## What you get

**For you**

- **Right now**: 25 songs that suit the time of day. It learns from what you play and when.
- **Your mixes**: up to four mixes built around the singers in your library, refreshed each day.
- **Add similar songs**: slips matching songs into what is coming up.
- **Sort by flow**: listens to the songs in your queue and orders them by tempo and key.
- **Your year**: the singers and songs you played most, and your listening each month.

**My picks**

- **Pins**: keep songs, artists and playlists one click away.
- **Moods**: Chill, Sleep, Focus and Energy. Right-click a song to set its mood yourself.
- **Credits**: who sang, wrote, composed and produced the song that is playing.
- **Start from a song** and **Play less often**: right-click any song, then choose Plainsong.

**Keep playing in the tray**, if you turn it on

- The cross hides MusicBee in the tray by the clock, and the music keeps playing.
- Click the tray icon, or open MusicBee again, to bring it back.
- Right-click the icon for play or pause, next song, and **Quit MusicBee**.

![Your year](images/your-year.png)

The three layouts are a Now Playing page with a big picture and the queue, and two looks for the Compact Player: Cover and Plain.

## Install

You need a Windows PC with [MusicBee](https://getmusicbee.com) already installed. It takes about two minutes, and you don't need to know any code.

**Step 1: Download.** At the top of this page, click the green **Code** button, then **Download ZIP**.

**Step 2: Unzip.** Open your Downloads folder, right-click the file, choose **Extract All**, then **Extract**.

**Step 3: Close MusicBee** if it is open.

**Step 4: Install.** Open the new folder and double-click **Install Plainsong**. A small window tells you when it is done. If Windows warns you about an unknown file, that is because this is a small home-made project. You can open the file in Notepad to see what it does before you choose **More info**, then **Run anyway**.

**Step 5: Switch it on.** Open MusicBee and do these once:

1. **The theme.** Click the menu at the top left, then **Select Skin**, then **Plainsong**.
2. **The panel.** Click the layout button beside the search box, then **Arrange Panels**. Find **plainsong** in the list on the right, drag it onto **right main panel**, and click **Save**.

You should now see a black and coral MusicBee, with a panel that says **For you** and **My picks**.

### Extras

- **Now Playing page:** open the Now Playing tab, click the layout button, then Main Panel, Theater Mode, **Plainsong Now Playing**.
- **Small window:** in the menu, choose Switch to Compact Player. Then open the menu again, choose Customise Panel, tick **theater skin**, and pick **Plainsong Cover** or **Plainsong Plain**.

- **Keep playing in the tray:** open the menu, then Edit, **Preferences**, **Plugins**. Find **Plainsong**, tick **Clicking the cross hides MusicBee in the tray**, and save. If you then see two MusicBee icons by the clock, untick **always show tray icon** under General.

### Let Claude do it

If you use Claude on your PC, in Claude Code or the Claude desktop app, you can paste this instead of steps 1 to 4:

> Install Plainsong for MusicBee on this PC from https://github.com/hevil26/plainsong-musicbee. Download the repository, follow its install-plainsong skill, and tell me what you will change before you change it.

Claude needs to be able to run commands on your PC for this. It uses the same installer, then walks you through step 5.

### If something goes wrong

| What you see | What to do |
| --- | --- |
| "MusicBee is open" | Close MusicBee fully, then double-click **Install Plainsong** again |
| "I could not find MusicBee's data folder" | Open MusicBee once, close it, and try again. For a portable copy, use the steps below |
| "I found more than one MusicBee data folder" | You have two versions of MusicBee. Use "Copy the files yourself" below, with the folder for the one you use |
| Plainsong is not in the skin list, or the panel is blank | Close MusicBee and open it again |
| You want the old look back | Menu, **Select Skin**, and pick another skin |
| The cross no longer closes MusicBee | That is the tray setting. Right-click the tray icon and choose **Quit MusicBee**, or untick the setting under Plugins |
| You want to remove it | Close MusicBee and double-click **Remove Plainsong** |

### Copy the files yourself

Close MusicBee, then copy these into MusicBee's data folder. Create any folder that is missing.

| File | Goes in |
| --- | --- |
| `install/mb_Plainsong.dll` | `Plugins` |
| `theme/Plainsong.xml` | `Skins` |
| the three files in `layouts` | `Plugins\TheaterMode.Embeded` |

To open the data folder, press the Windows key and R together, paste one of these, and press Enter:

- Desktop version: `%AppData%\MusicBee`
- Microsoft Store version: `%LocalAppData%\Packages\50072StevenMayall.MusicBee_kcr266et74avj\LocalCache\Roaming\MusicBee`

## Is it safe?

It was made and tested on Windows 11 with the Microsoft Store version of MusicBee 3.7. It should work in the desktop version too, but that has not been tested.

- It never goes online. There is no network code in it.
- It never changes your music files, tags or saved playlists.
- Pressing a mood, mix or pin replaces the current queue.
- The tray setting is off until you turn it on. While MusicBee is hidden, it checks twice a second whether you have opened MusicBee again. At any other time it checks nothing.
- It keeps three small text files in a `Plainsong` folder inside the data folder: your choices, your play history, and the tempo and key it worked out.

Moods and similar songs come from titles, tags, playlists and credits, so they are only as good as what your files contain.

## Build

The add-on is a .NET Framework class library. With Mono on Linux, from the `src` folder:

```
A=/usr/lib/mono/4.6.2-api
mcs -target:library -optimize -out:mb_Plainsong.dll -nostdlib -noconfig \
  -r:$A/mscorlib.dll -r:$A/System.dll -r:$A/System.Core.dll \
  -r:$A/System.Drawing.dll -r:$A/System.Windows.Forms.dll *.cs
```

## Credits

- The theme is built on **Cheetah DNA** by **hiccup**, who shares it for anyone to edit and publish. [See the forum thread](https://getmusicbee.com/forum/index.php?topic=35418.msg193646#msg193646). Thank you.
- `src/MusicBeeInterface.cs` is MusicBee's plugin interface, in the copy kept by [DiscordBee](https://github.com/sll552/DiscordBee) under the Apache License 2.0. The licence is in `third-party`.
- [MusicBee](https://getmusicbee.com) is made by Steven Mayall. This project is not connected to it.

## Licence

[MIT](LICENSE). You can use, change and share this, as long as you keep the copyright notice.

Two parts come from other people and keep their own terms: `src/MusicBeeInterface.cs` is under the Apache License 2.0, and the theme's Cheetah DNA comments should stay in the file, as its author asks.
