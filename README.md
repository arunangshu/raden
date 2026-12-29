# Raden 螺鈿

![Miku and her echoes dancing on a moonlit lake in front of Mount Fuji](installer/img/scene.png)

A music visualiser for Windows. It listens to whatever your computer is playing, your microphone, or both. It finds the tempo by itself, transcribes the notes, reads the mood, and has Hatsune Miku dance to the result.

Raden is the Japanese craft of inlaying mother-of-pearl into black lacquer, and the look follows from it: dark water, gold dust, and shell that changes colour with the angle. Four of the five scenes are real places in Japan, built from elevation data.

## Install

Download **Raden-Setup** from [Releases](https://github.com/arunangshu/raden/releases/latest) and run it. It shows how to use Raden, then installs it.

- Administrators get Program Files and are asked for permission once. Everyone else gets their own folder without a password. You can choose another folder in both cases.
- The installer is not signed, so Windows may show "Windows protected your PC". Choose **More info**, then **Run anyway**.
- You need 64-bit Windows 10 (version 2004) or 11, a graphics card with DirectX 11, and about 550 MB of disk space.

Then play music in Spotify, a browser or anything else, and start Raden. It always opens in full screen, with the echo dancers on and the readout visible. Press Esc for a window.

Move the mouse to see the menu. It hides by itself after a moment, or straight away when you click the scene or press Tab. While it is open, the name of the scene is shown at the top. In full screen there is also an Exit button at the bottom right.

## What drives what

| In the music | On screen |
| --- | --- |
| Beat and bar | Moves land on the beat. Camera cuts wait for the bar |
| Kick | Rings on the water, a crown of gold spray, a halo around the moon, a gold wave pattern around the edge of the picture |
| Snare | Sparks leaving Miku's outline, fans of light at the sides |
| Energy | How much is on stage: fireworks, fountains and sparks for energetic songs, or mist, stars and still water for calm ones |
| Notes | Every transcribed note rises as an inlay behind her. Left is low, right is high, and related notes get related colours |
| Chord | Colour of the shell |
| Eight frequency bands | One bean cat each. They jump when their band jumps |
| Full spectrum | The needles around the moon, the lights of the towns |
| Singing | Miku's mouth follows the vowels |
| Drop | Gold burst, star eyes, and four glass echoes that dance slightly behind her |
| Mood | Chooses the scene, her expression and the way she moves |
| Cover art | Tints the accent colour |

In sad and calm songs the beat effects are replaced by one soft ring every second slow beat and a faint glow that breathes at the edges.

## How she moves

| Style | Chosen for |
| --- | --- |
| Dance | Most songs with a beat |
| Rock | Rock and metal with high energy |
| Ballad | Sad songs. Slow and sung to the listener |
| Tender | Calm and gentle songs |
| Waltz | Gentler songs in three |

Ballad and Tender move at half the counted tempo when the count is fast, and the readout then shows the slower number.

The style follows the mood, genre and metre once the reading is steady, which takes several seconds. If it picks wrong, choose one in the menu or press M.

## The five scenes

| Key | Scene | Place | Suits |
| --- | --- | --- | --- |
| 1 | 鏡湖 Kagami, Moonlit Lake | Mount Fuji across Lake Kawaguchi | Calm |
| 2 | 彼岸 Higan, Spider Lilies | Northern Alps at dusk | Melancholic |
| 3 | 貝殿 Kaiden, Shell Palace | Imaginary, a hall inside a shell | Epic |
| 4 | 金嵐 Arashi, Golden Storm | Hotaka peaks | Aggressive, party |
| 5 | 花火 Hanabi, Festival Night | Lake Suwa | Happy |

The mountains have the shape of the real ones, with their height exaggerated in places. Flowers, lanterns, rocks and sky are added.

Press 0 to let the mood choose. Scenes change at a new section, at a drop, or when the mood has clearly shifted. Except at a drop, the change waits for the next bar line.

## Keys

| Key | Action |
| --- | --- |
| F11, double-click | Full screen |
| Esc | Leave full screen |
| Drag, mouse wheel | Look around, zoom |
| Space | Next camera shot |
| 1 to 5, 0 | Pick a scene, or automatic |
| M | Choose her moves, or automatic |
| Click the scene, Tab | Hide or show the menu |
| S | Computer, microphone, or both |
| T | Keep the echo dancers on stage |
| C | Show or hide the cats |
| Left, Right | Shift the timing by 10 ms |
| R | Find the beat again |
| I | Keep the readout visible |
| P | Save a picture to Pictures\Raden |
| H | Help and credits |

## Tempo

You never type in a BPM. A neural network listens to the last 20 seconds about once a second and measures where the beats are. An internal clock runs between measurements and is pulled towards each new one, in both speed and position. If the first estimate is off by one BPM, the clock corrects itself instead of drifting.

If the picture is early or late compared with what you hear, shift it with the arrow keys. The setting is remembered for each audio device. Bluetooth output gets 170 ms added automatically.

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
- **The microphone does nothing:** allow desktop apps to use it in Windows Settings, under Privacy, Microphone.
- **It is slow:** choose Low under Quality in the menu.
- **It stopped:** the log is `%LOCALAPPDATA%\Raden\raden.log`.

All analysis runs on this computer. No sound is recorded or sent anywhere.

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
powershell -ExecutionPolicy Bypass -File installer\build.ps1 -Version 1.0.0
```

The result is in `dist`. The model's terms allow it inside a fan-made game, so please do not sell a build or use one commercially.

## Credits and licences

**The code is free to reuse** under the [MIT licence](LICENSE): everything in `src` and `shaders`, the build files and the installer script.

The MIT licence does not cover the work of other people that Raden uses, which is everything in `assets` and the pictures in `installer/img`. Those keep their own terms, listed below. Some allow only non-commercial use, so the finished app, with everything in it, is for personal, non-commercial use.

- **Model: RIDEREX式 初音ミク改変**, by [RIDEREX](https://www.youtube.com/@RIDEREX). The cat ears and tail are additions made by this program. The model's terms do not allow passing on the model data by itself, so it is not in this repository, and the installer carries it only as part of the app. They also rule out commercial use, NFTs and AI training. An installed copy has the full terms in `assets\miku-terms.txt`.
- **Hatsune Miku** © Crypton Future Media, INC. [www.piapro.net](https://www.piapro.net). Raden is a fan work and is not made or endorsed by them.
- **Dance motion:** [Bandai Namco Research Motiondataset](https://github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset), CC BY-NC 4.0. Retargeted and retimed to the beat.
- **Beat tracking:** [Beat This!](https://github.com/CPJKU/beat_this), CPJKU, MIT.
- **Notes:** [Basic Pitch](https://github.com/spotify/basic-pitch), Spotify, Apache 2.0.
- **Mood and genre:** [Essentia models](https://essentia.upf.edu/models.html), Music Technology Group, UPF, for non-commercial use, files unchanged.
- **Skies and textures:** [Poly Haven](https://polyhaven.com), CC0.
- **Moon:** NASA's Scientific Visualization Studio, from Lunar Reconnaissance Orbiter Camera data.
- **Landscape elevation:** [Terrain Tiles](https://registry.opendata.aws/terrain-tiles/), courtesy of Mapzen. Sources include SRTM, GMTED2010 and ETOPO1, and ALOS World 3D by JAXA.
- **Libraries:** .NET, Vortice.Windows, NAudio and ONNX Runtime, all MIT.

All licence texts are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
