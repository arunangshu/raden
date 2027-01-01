# Raden 螺鈿

![Miku and her echoes dancing on a moonlit lake in front of Mount Fuji](installer/img/scene.png)

A music visualiser for Windows. It listens to whatever your computer is playing, your microphone, or both. It finds the tempo by itself, transcribes the notes, reads the mood, and has Hatsune Miku dance to the result.

Raden is the Japanese craft of inlaying mother-of-pearl into black lacquer, and the look follows from it: dark water, gold dust, and shell that changes colour with the angle. Six of the seven scenes are real places, built from elevation data.

It can also play your own music and video files, with the chords worked out beforehand, take a song apart and show the notes of every instrument, fetch songs from a link, and record what the computer plays.

Created by **Arunangshu Karmakar**.

## Install

Download **Raden-Setup** from [Releases](https://github.com/arunangshu/raden/releases/latest) and run it. It shows how to use Raden, then installs it.

- Administrators get Program Files and are asked for permission once. Everyone else gets their own folder without a password. You can choose another folder in both cases.
- The installer is not signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**.
- You need 64-bit Windows 10 (version 2004) or 11, a graphics card with DirectX 11, and about 1 GB of disk space.

Then play music in Spotify, a browser or anything else, and start Raden. It always opens in full screen, with the echo dancers on and the readout visible. Press Esc for a window.

Move the mouse to see the menu. It hides by itself after a moment, or straight away when you click the scene or press Tab. While it is open, the name of the scene is shown at the top. The pink button in the top right corner of the menu closes Raden.

Scene and Moves follow the music while **Auto** is on. The arrows beside the name choose another one, and a click on the name keeps the present one. The last line has the storage, the help page, the update button, and a bin for removing Raden. Rest the mouse on a button to read what it does.

Every box with cat ears can be pulled. Where the mouse turns into an open paw, hold the button and move: the box swings along, and bounces back to its place when you let go.

The mouse is a paw everywhere in Raden. One toe points on a button, a small paw holds the line in a text field, arrows with cat ears move sliders and the edges of a window, and a cross of them turns the camera. The pointer glows in the colour of the scene: it breathes in calm music and flashes with the beat in energetic songs. It grows and shrinks with the text when you change the size of the window, and a larger pointer in the settings of Windows makes it larger here too.

### New versions

Each time Raden starts, it asks GitHub whether there is a newer version. If there is one, it shows what has changed since yours:

- **Update** downloads the installer in the background, so you can go on using Raden. Move the mouse to see how far it is. When the file is complete and matches its checksum, the box comes back with **Install now**. Raden then closes, installs the new version and opens it. Your settings stay. If Raden is in Program Files, Windows asks for permission once. Before that it looks through the whole installer, which can take up to a minute. Raden goes on meanwhile and tells you when to say **Yes**.
- **Not now** closes the box until the next start. The round arrows at the bottom of the menu hop until you update. An installer that is already downloaded is kept and checked again, so it does not have to be downloaded twice.

Raden keeps only the newest installer, and deletes it once it is installed. If a download is cut off, it goes on from there next time. Cancel deletes it.

Without internet, or when there is nothing new, you see nothing. Click the round arrows to ask again at any time. Updates inside Raden came with 1.1.1, so if you have 1.0.0 or 1.1.0, please install the newest version by hand once.

### Removing Raden

The bin at the end of the menu removes Raden from the computer. A click on it only opens a box, so you can look at it without any risk. The box tells what goes, what stays and how much room that takes, and a cat from the stage hopes that you press **Keep Raden**.

To really remove it, press **Remove Raden** and then **Yes, remove it**. For five seconds you can still change your mind. Then the uninstaller starts, and if Raden is in Program Files, Windows asks for permission. A No there keeps everything as it is. Your songs, your recordings and the library in `Downloads\Raden` stay. Your settings stay too, unless you tick **Delete my settings too**. A stored YouTube sign-in is always deleted. If you want the room back as well, **Manage storage** opens the Storage box, where you choose what to delete. Closing it leads back.

You can also remove Raden in the settings of Windows, under Apps.

## What drives what

| In the music | On screen |
| --- | --- |
| Beat and bar | Moves land on the beat. Camera cuts wait for the bar |
| Kick | Rings on the water, a crown of gold spray, a halo around the moon, a gold wave pattern around the edge of the picture |
| Snare | Sparks leaving Miku's outline, fans of light at the sides |
| Energy | How much is on stage: fireworks, fountains and sparks for energetic songs, or mist, stars and still water for calm ones |
| Notes | Every transcribed note rises as an inlay behind her. Left is low, right is high, and related notes get related colours |
| Chord | Colour of the shell. Chord names change on the beat |
| Eight frequency bands | One bean cat each. They jump when their band jumps, and their faces follow the mood |
| Full spectrum | The needles around the moon, the lights of the towns |
| Singing | Miku's mouth follows the vowels. It stays closed while there is only music |
| Drop | Gold burst, star eyes, and four glass echoes that dance slightly behind her |
| Mood | Chooses the scene, her expression and the way she moves. The strongest mood is named in the readout |
| Cover art | Tints the accent colour |

In sad and calm songs the beat effects are replaced by one soft ring every second slow beat and a faint glow that breathes at the edges.

## How she moves

| Style | Chosen for |
| --- | --- |
| Dance | Most songs with a beat |
| Groove | Hip hop, funk, soul, reggae |
| Rock | Rock and metal with high energy |
| Ballad | Sad, quiet songs. Slow and sung to the listener |
| Lyric | Sad songs with a beat, whatever the genre |
| Tender | Calm and gentle songs |
| Waltz | Gentler songs in three |
| Royal | Grand, ancient, epic music |
| Haunted | Dark and uncanny music |

Dance, Groove and Lyric are put together while the song plays. She has a store of short phrases danced by real people, and Raden picks each next one by energy, by how well it joins the last, and by how long ago she did it. So a song never gets the same dance twice. The other styles are poses and gestures written for her, joined in the same way. In a long song she also changes to a second style that suits the mood, then back.

Ballad, Tender and the other slow styles move at half the counted tempo when the count is fast, and the readout then shows the slower number.

The style follows the mood, genre and metre once the reading is steady, which takes several seconds. If it picks wrong, choose one in the menu or press M.

## The seven scenes

| Key | Scene | Place | Suits |
| --- | --- | --- | --- |
| 1 | 鏡湖 Kagami, Moonlit Lake | Mount Fuji across Lake Kawaguchi | Calm, sad, happy |
| 2 | 彼岸 Higan, Spider Lilies | Northern Alps at dusk | Melancholic, happy |
| 3 | 貝殿 Kaiden, Shell Palace | Imaginary, a hall inside a shell | Solemn, happy |
| 4 | 金嵐 Arashi, Golden Storm | Hotaka peaks | Aggressive, party |
| 5 | 花火 Hanabi, Festival Night | Lake Suwa | Happy, party |
| 6 | 𓅜𓐍𓏏𓈀 Akhet, Valley of Kings | The pyramids of Giza | Epic, grand, ancient |
| 7 | 幽谷 Yukoku, Haunted Lake | Mount Osore | Epic, dark, uncanny |

The mountains have the shape of the real ones, with their height exaggerated in places. Flowers, lanterns, rocks and sky are added.

The columns in the Valley of Kings carry real Egyptian: a royal line with Miku's name in the ring, the refrain "make a beautiful day" from the old banquet songs, and wishes for life, prosperity and health. *Akhet* means horizon, and also the tomb of a king. It is part of the ancient name of the Great Pyramid.

Press 0 to let the mood choose. Epic music goes back and forth between the last two. Scenes change at a new section, at a drop, or when the mood has clearly shifted. Except at a drop, the change waits for the next bar line.

## Playing a file

Click the file button under Listen to, or press U. A box shows the songs and videos in `Downloads\Raden`, and songs from other folders that you have played before, with their covers and lengths. Once a song has been played, its tempo and key are there too, and a mark when its instruments are ready. Type a few letters to find a song, or choose a kind of file. If it is not there, **Browse** opens the file dialog of Windows, and **Look for it online** searches the internet. You can also drop a file on the window.

Raden plays MP3, M4A, FLAC, OGG, Opus, WAV, WMA and most videos (MP4, MKV, WebM, AVI). Music from other programs, such as Spotify or a browser, is paused just before the file begins, as long as it shows up in the media controls of Windows.

- Raden reads the whole song first, so chords and beats are exact and appear in time. The next chords are shown on the wave.
- Drag on the wave to move. Pull the mouse up or down while dragging for finer steps.
- **Repeat a part (A–B)**, for practising. Click the A–B button where the part starts and again where it ends, or press A and B. Shift and a drag along the wave marks a part at once. The part lies on the wave as a box with cat ears, and you can drag both of its edges. The marks keep to the nearest beat, so the part goes round in time, also when the song is slower or in another scale. For an exact place without the beat, pull the mouse up or down while you drag an edge. Another click on the button plays the whole song again. **Save part** in the player saves only what lies between the marks.
- **Speed** and **Scale** in the readout have − and + on both sides. Scale moves the music in half tones, up to an octave each way. Speed goes from half to double. Speed leaves the pitch alone, and pitch leaves the speed alone. Hold a button to keep going, and use ↺ to go back.
- **Save** appears in the player once you have marked a part, changed the pitch or the speed, or switched off instruments in the orchestra. It saves the part or the whole song as you hear it now, as MP3, M4A, FLAC, WAV or WMA. Title, artist and cover go with it, and the change is added to the title, for example "(+3, 0.90×)" or "(0:42–1:10)". When more than one thing is changed, a box lists them, and you choose which of them go into the file. Of a video only the sound is saved.

### Covers and details

- **A cover for every song.** Click the picture in the player to see it large. If the song has none, the same place is empty: click it, choose a picture, then drag and zoom until the square shows the piece you want. You can also drop a picture on the open box, or paste one with Ctrl + V. Raden writes it into the file, so other players show it too.
- **Save picture** in the large view copies the cover to `Pictures\Raden`.
- **Change cover** asks first, because the old cover cannot be brought back. Both stand side by side, and **Save the old cover** keeps a copy before you replace it.
- **The pencil** after the title opens the details: title, artist, album, track, year, genre, composer, comment, and whatever else the file holds. **Add a field** makes room for anything of your own, such as a mood or a language.

This works for songs, videos and recordings: MP3, FLAC, WAV, AIFF, OGG, Opus, M4A, WMA, WMV, MP4, MOV, 3GP, MKV, MKA, WebM and AVI. WebM and AVI have room for details but not for a cover. Plain AAC and a few rare kinds have room for neither, and Raden says so.

Only what you change is written. Sound and picture are copied as they are, without converting them again. Raden first writes a new file beside the old one, compares the two, and only then lets them change places. If anything is not right, your file stays as it was. The name of the file does not change.

## The orchestra: every instrument by itself

![The orchestra in the large view: the notes of every instrument, and beside them falling notes on piano keys and a guitar neck, a kitten playing drums, and a violin](installer/img/orchestra.jpg)

Press **Split** in the player, or O. Raden takes the song apart, gives every instrument a seat and writes down what it plays, while the music goes on.

| Way | Players | Time for a song of four minutes | Needs |
| --- | --- | --- | --- |
| Quick | Voice, piano, guitar, bass, drums, others | Less than two minutes on a fast graphics card, longer on a processor alone | Nothing special |
| Fine | Also strings, winds, keys, bells, sitar, acoustic and electric guitar apart | About six minutes | A graphics card with 12 GB |

Raden learns from every split how long your computer takes, and tells you before it starts. The latest splits count most.

- **Listen:** each player has a headphone that works like a checkbox. Only the ticked ones play. When none is ticked, all of them play. Rest the mouse on a player to change its volume.
- **Watch:** ticking a headphone also opens an animation of that instrument, with the notes arriving as they are played. The eye beside the headphone shows and hides it. To watch an instrument without changing the sound, rest the mouse on it and press only its eye.
- **Large:** the button to the left of the close button, or F, makes the orchestra fill the window. The dance scene then lies blurred behind it and is drawn very small, which leaves the graphics card free. The animations stand beside the lines of notes there. Up to four fit in the large view and two in the small box; when you open one more, the oldest closes its eye.
- **Letters:** each note is a letter, and the dashes behind it show how long it lasts, one for every half beat. A letter without a line is in the middle octave, so C is C4. One line above is an octave higher, two lines below are two octaves lower. The instruments you have chosen get more room, so that all tones of their chords have a line of their own.
- **Guitars and bass** show what a piano cannot do. When a tone is bent, slid or trembles, its line moves with it, and a curve joins two notes that were played with one stroke. When the amplifier distorts, the line becomes jagged and glows.
- **Staff:** the same notes on a staff. Guitar and bass are written an octave higher than they sound, as usual.
- Turn the wheel over the notes to zoom, and click in the lines of notes to jump there. The notes follow the pitch and the speed you have chosen.
- **Save** one instrument or all of them as MP3, M4A, FLAC, WAV or WMA, or the notes as a MIDI file for a notation program. If the pitch or the speed is changed at that moment, Raden shows what is different and asks whether to save it **Changed** or **Original**. Every line can be left out with a click, so you can keep the slower speed but the scale of the song. If a part is marked, it also asks whether you want only the part or the whole song, and the notes are cut to match.
- **Save your mix, for example for karaoke.** Choose some instruments with the headphones, or turn some down, and press Save. You can save the song as you hear it in one file, such as "(without voice)", only the chosen instruments as separate files, or every instrument. This also works together with another pitch and speed, **Changed** or **Original**.
- **Readout:** with I, speed, scale, chord and mood stay beside the orchestra, in the large view too. Without it, the head of the orchestra shows the song, the time, the tempo with a small metronome, the scale and the speed while the mouse rests.

| Instrument | Animation |
| --- | --- |
| Piano, keys | A keyboard, and notes that fall on the keys |
| Guitars, bass, sitar | The neck, and notes that fall on the right string and fret, each tone of a chord on its own string. Slides move along the string, bends push it aside, and distortion makes the pickups glow |
| Drums | A kitten behind a drum kit, whose sticks land with the music |
| Voice | A kitten that sings its way along the melody |
| Winds | Pan pipes that breathe leaves |
| Strings | A violin with a string for every tone, and a bow |
| Bells | A glockenspiel with two mallets |
| Others | Stars that fall into a pond |
| Effects | Northern lights that follow the loudness |

The notes are written by neural networks and are not free of mistakes. Clear single instruments come out best, and dense chords worst. Which string and fret a guitarist really used cannot be heard, so Raden picks a comfortable fingering.

## What Raden keeps

Raden remembers every file of more than 20 seconds that you play: beats, chords, key, mood, and the split instruments as FLAC files. The next time, all of it is there at once. It lies in `Raden\Library` inside your Downloads folder, one folder for each song. Raden knows a song by its sound, so you can rename the file, move it or change its tags.

Every split remembers which model and which version of Raden made it. The orchestra and the storage list show it. When a song was split by a version that heard less, or by the quick model although your computer can do the fine one, Raden says so and offers to write only the notes of guitars and bass again, which takes well under a minute, or to split the song anew. The old split stays until the new one is ready.

There is no size limit. **Storage**, in the last line of the menu, tells how much room everything takes together, and has two pages. **Remembered songs** shows every song with its cover and what it takes in the library, and deletes one song, all splits, or everything. A grey cat in the place of the cover means that the file of the song is gone or has moved. Your song files are not touched there. Removing Raden leaves the library in place.

**Downloads** shows the files in `Downloads\Raden` themselves. Tick what you want to see: songs, videos, versions you saved with another pitch, speed or mix, recordings, instruments, notes, and other files. A click plays a song. The folder button shows a file in Windows Explorer, and the bin deletes it after a second press. Deleted files go to the Windows recycle bin.

## Songs from a link

Click the chain under Listen to, press Ctrl + V with a link, or drop it on the window. For YouTube and most other sites you choose video (MP4, up to 720p) or audio only (MP3). For Spotify and similar sites Raden reads only the title and shows matching videos to choose from. While the computer plays a song, the download button in the panel at the bottom left does the same for that song.

**Already downloaded?** Raden compares the song you look for with the files in `Downloads\Raden` and with the songs it has played before. If one fits, it stands above the results, and **Play it** opens it at once. This also works while you type, and when the file has a slightly different name. Results and album songs that you have carry a small mark, and so does the download button in the panel at the bottom left. You can still download a song again.

**Listen before you download.** Rest the mouse on a result and press the play button on its picture, or press Space for the chosen one. The row opens and the sound begins at the part that people play again most, marked with a heart. Click or drag along the line to hear another part; the higher the line, the more often that part is played again. The picture shows what happens in the video at that moment. Until you press play it is only the thumbnail. Your own song and the music of other programs wait meanwhile and go on afterwards. Not every site tells which part is popular or has such pictures; then the preview begins about a third of the way in. Raden asks about the chosen result ahead of time, so that one usually starts at once, and the others need a few seconds.

You choose the place in the normal Windows save window. Raden then downloads the file and plays it. The first time, it fetches [yt-dlp](https://github.com/yt-dlp/yt-dlp), and FFmpeg and Deno if they are missing. Most songs need no sign-in. If YouTube insists on one, Raden says so and shows the steps for making a cookie file, which it stores encrypted for your Windows account. Such a sign-in wears out after a while. Raden notices this and asks for a new one.

Please download only what you are allowed to, for personal use.

## Computer sound: controls and recording

While Raden listens to the computer, the panel at the bottom left controls the app that plays, such as Spotify or a browser: play, pause, next, previous, position and volume. Buttons that the app does not offer stay hidden.

**Record** saves what Raden hears, from the computer, the microphone or both. You can pause and go on. Stop opens the normal Windows save window, with MP3 as the default and M4A, FLAC, WAV and WMA to choose from. The first folder is `Raden` inside your Downloads folder. Title, artist, album and cover are written into the file when the player tells Windows about them. Windows Explorer does not show covers in WAV files.

### Song names from the microphone

Windows cannot say what a loudspeaker in the room is playing. Choose **Mic**, then **Which Song is This?**, and agree to use Shazam for personal, non-commercial purposes only. Raden asks for this once. From then on Raden finds the names by itself, until you switch off **Find their names** in the menu. It shows title, artist, cover and the place in the song, and a recording gets them too. A name usually appears after five to ten seconds.

Raden asks again by itself when music starts after a pause, when the song should be over, and every 15 to 30 seconds in between, because a DJ leaves no pause. The round arrow beside the title, or N, asks at once. The arrow down looks for the song on YouTube.

Only a fingerprint leaves the computer: the loudest points of the spectrum, about 700 bytes. The sound itself is never sent, and Shazam gets a new random number instead of an identity at every start. It does see your internet address, like every website.

Raden is not made or endorsed by Shazam or Apple. It uses the service in an unofficial way, so it may stop working one day. Shazam is for personal, non-commercial use.

Please record only what you are allowed to.

## Keys

| Key | Action |
| --- | --- |
| F11, double-click | Full screen |
| Esc | Close the orchestra, or leave full screen |
| Drag, mouse wheel | Look around, zoom |
| V | Next camera shot |
| 1 to 7, 0 | Pick a scene, or automatic |
| M | Choose her moves, or automatic |
| Click the scene, Tab | Hide or show the menu |
| S | Computer, microphone, or both |
| N | Microphone: which song is this? |
| T | Keep the echo dancers on stage |
| C | Show or hide the cats |
| R | Find the beat again |
| I | Keep the readout visible, beside the orchestra too |
| P | Save a picture to Pictures\Raden |
| H | Help and credits |
| Space | Play and pause |
| Ctrl + Left, Right | Previous, next song. In a file: bar by bar |
| Up, Down | Volume |
| U, Ctrl + O | Choose a song to play. Ctrl + O once more opens the file dialog of Windows |
| Ctrl + V, Ctrl + L | Open a link |
| Space, ← → in the results | Listen to the chosen result, 5 seconds back or on |
| D | Download the song that the computer plays |
| O | In a file: the orchestra |
| F | In the orchestra: fill the window, or small again |
| + − | In a file: half a tone higher, lower |
| , . | In a file: slower, faster |
| Left, Right | In a file: 5 seconds, with Shift 1 second. Otherwise: shift the timing by 10 ms |
| Home, L | In a file: to the start, repeat |
| A, B | In a file: a part that repeats, from here, to here |
| Shift + drag | On the wave: repeat this part |
| Ctrl + R, Ctrl + S | Record or pause, stop and save |

## Tempo

You never type in a BPM. A neural network listens to the last 20 seconds about once a second and measures where the beats are. An internal clock runs between measurements and is pulled towards each new one, in both speed and position. If the first estimate is off by one BPM, the clock corrects itself instead of drifting.

If the picture is early or late compared with what you hear, shift it with the arrow keys, or with Timing in the menu. The setting is remembered for each audio device. Bluetooth output gets 170 ms added automatically.

A microphone has a timing of its own for each screen. A television shows every picture a little late. It holds back its own sound by the same time, but not the music in your room. So with a microphone Raden shows the beat ahead: by 200 ms on a television, and by 60 ms on a smaller screen. **Measure** next to Timing finds the exact value: Raden plays six short sounds through the loudspeakers and listens for them. This is right when the sound comes from the screen itself.

Music without a steady pulse, such as a freely played orchestra piece, can take longer to lock or give a wrong tempo.

## Picture quality

Raden adapts to the graphics card in the first seconds and remembers the result. It draws the 3D scene with fewer lines and less detail, and leaves the resolution of the monitor alone. It aims for 60 pictures a second. A card that cannot hold that at about 720p gets an even 30 with a sharper picture.

| Quality | Detail | Largest picture |
| --- | --- | --- |
| High | Everything | The whole screen, up to 4K and beyond |
| Medium | Fewer sparks and flowers, simpler edges | 1440p |
| Low | Fewer still, smaller reflections | 1080p |

Auto is the default. You can fix one of the three in the menu, and the number of lines still adapts.

Measured in full screen on a 4K television: an RTX 5080 draws High in 4K at 60. Intel Iris Xe, the graphics built into a laptop processor, draws Low at about 720p to 830p, mostly at 30.

Raden uses the fastest graphics card. To make it use the economical one, open Windows Settings, System, Display, Graphics, add Raden and choose power saving.

## Flashing light

Raden contains flashes, fast motion and sudden bright bursts, mostly on drops. It is not suitable for people with photosensitive epilepsy.

## If something is wrong

- **Nothing moves:** check that the sound goes to the default Windows output. The active device is shown under the controls.
- **The microphone does nothing:** allow desktop apps to use it in Windows Settings, under Privacy, Microphone. A quiet microphone is no problem, because Raden raises its level by itself.
- **It is slow:** choose Low next to Quality in the menu.
- **It stopped:** the log is `%LOCALAPPDATA%\Raden\raden.log`.

All analysis runs on this computer, also the splitting. Raden uses the internet only when you search for a song, download one, check a sign-in, let Shazam name what the microphone hears, or start Raden: then it asks GitHub for new versions. Nothing is recorded unless you press Record.

## Build it yourself

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```
git clone https://github.com/arunangshu/raden
cd raden
dotnet build -c Release
bin\Release\net8.0-windows10.0.19041.0\win-x64\Raden.exe
```

The Miku model is not in the repository. The first time you start your own build, Raden opens the [author's page](https://piapro.jp/t/t8-P) for you (free, needs a login) and asks for the zip you downloaded there: RIDEREX式 初音ミク Ver1.6.

To build the installer you also need [Inno Setup](https://jrsoftware.org/isinfo.php) 6.7 or newer and the Visual Studio 2022 Build Tools with C++. Put the model in `assets\miku`: the `.pmx` file renamed to `miku.pmx`, `Read_Me.txt`, and the `tex` folder. Then run:

```
powershell -ExecutionPolicy Bypass -File installer\build.ps1
```

The result is in `dist`, with the version number from `Raden.csproj`. For an installer to appear as an update, attach it to a GitHub release with the tag `v<version>` and write the changes as a list between two marks, which GitHub does not show:

```
<!-- changes -->
- **What is new:** one line for each change
<!-- /changes -->
```

The address that Raden asks is in `src/Net/Updater.cs`.

The model's terms allow it inside a fan-made game, so please do not sell a build or use one commercially.

## Credits and licences

Raden © 2026 Arunangshu Karmakar. **The code is free to reuse** under the [MIT licence](LICENSE): everything in `src` and `shaders`, the build files and the installer script.

The MIT licence does not cover the work of other people that Raden uses, which is everything in `assets` and the pictures in `installer/img`. Those keep their own terms, listed below. Some allow only non-commercial use, so the finished app, with everything in it, is for personal, non-commercial use.

- **Model: RIDEREX式 初音ミク改変**, by [RIDEREX](https://www.youtube.com/@RIDEREX). The cat ears and tail are additions made by this program. The model's terms do not allow passing on the model data by itself, so it is not in this repository, and the installer carries it only as part of the app. They also rule out commercial use, NFTs and AI training. An installed copy has the full terms in `assets\miku-terms.txt`.
- **Hatsune Miku** © Crypton Future Media, INC. [www.piapro.net](https://www.piapro.net). Raden is a fan work and is not made or endorsed by them.
- **Dance motion:** [Bandai Namco Research Motiondataset](https://github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset), CC BY-NC 4.0, and DeepDance: Motion capture data of improvised dance (2019) by B. Wallace, K. Nymoen, C. P. Martin and J. Tørresen, CC BY 4.0. Both retargeted, cut and retimed to the beat.
- **Beat tracking:** [Beat This!](https://github.com/CPJKU/beat_this), CPJKU, MIT.
- **Notes:** [Basic Pitch](https://github.com/spotify/basic-pitch), Spotify, Apache 2.0.
- **Splitting a song:** [Demucs](https://github.com/adefossez/demucs), Meta, MIT, and [DeFormer](https://github.com/facebookresearch/DeFormer), Meta FAIR, CC BY-NC 4.0.
- **Notes of single instruments:** [hf_midi_transcription](https://github.com/xavriley/hf_midi_transcription), Xavier Riley, MIT. Its guitar and bass networks were trained further for Raden, so that they understand distorted sounds, with [GuitarSet](https://zenodo.org/records/3371780) (Q. Xi and others), [Guitar-TECHS](https://zenodo.org/records/14963133) (H. Pedroza and others) and [BabySlakh](https://zenodo.org/records/4603870) (E. Manilow and others), all CC BY 4.0. [ADTOF](https://github.com/MZehren/ADTOF) for drums, M. Zehren and others, and [GAME](https://github.com/openvpi/GAME) for singing, Team OpenVPI, both CC BY-NC-SA 4.0. All converted to ONNX and made smaller.
- **Chords:** [BTC](https://github.com/jayg996/BTC-ISMIR19), Jonggwon Park and others, MIT.
- **Finding the voice:** [Spleeter](https://github.com/deezer/spleeter), Deezer, MIT.
- **Song names:** Shazam, an Apple service. The fingerprint follows [shazam-for-real](https://github.com/AlekseyMartynov/shazam-for-real) by Aleksey Martynov, ISC.
- **Mood and genre:** [Essentia models](https://essentia.upf.edu/models.html), Music Technology Group, UPF, for non-commercial use, files unchanged.
- **Skies and textures:** [Poly Haven](https://polyhaven.com), CC0.
- **Moon:** NASA's Scientific Visualization Studio, from Lunar Reconnaissance Orbiter Camera data.
- **Landscape elevation:** [Terrain Tiles](https://registry.opendata.aws/terrain-tiles/), courtesy of Mapzen. Sources include SRTM, GMTED2010 and ETOPO1, and ALOS World 3D by JAXA.
- **Fonts:** [Zen Maru Gothic](https://fonts.google.com/specimen/Zen+Maru+Gothic) and [Noto Sans Egyptian Hieroglyphs](https://github.com/notofonts/egyptian-hieroglyphs), both SIL Open Font License 1.1.
- **Libraries:** .NET, Vortice.Windows, NAudio, NVorbis, Concentus.OggFile and ONNX Runtime, all MIT, Concentus, BSD, and DirectML, Microsoft.
- **Downloads:** [yt-dlp](https://github.com/yt-dlp/yt-dlp), [FFmpeg](https://ffmpeg.org) and [Deno](https://deno.com), which are fetched from their makers when needed and are not part of Raden.

All licence texts are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
