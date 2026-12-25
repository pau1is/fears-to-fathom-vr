# Fears to Fathom VR

**[Описание и установка на русском](#на-русском)**

A 6DOF VR mod with motion controllers for **Fears to Fathom**, built as a BepInEx 5 plugin.

| Episode | Unity | How VR is turned on |
|---|---|---|
| 1 – Home Alone | 2018.4 | Unity's built-in VR (OpenVR) is switched on in the game's data files |
| 2 – Norwood Hitchhike | 2020.3 | Valve's OpenVR XR plugin is added; the mod starts it itself (the game has no XR Management) |
| 4 – Ironbark Lookout | 2021.3 | Same as Episode 2 |

Episodes 1 and 2 are tested with a Quest 3 over Link + SteamVR. Episode 4 is tested with a Quest 3 over Link, with SteamVR and directly on Meta Horizon Link.

## Features

- Head tracking with full 6DOF:
  - room-scale walking moves the character;
  - walls stop your head.
- Hands and a pointing ray:
  - you use doors, items and NPCs by pointing at them, and the ray turns yellow when you can use something;
  - picked-up items are held in your hand.
- Menus, dialogues, subtitles and the phone appear on a panel in front of you:
  - you click with the trigger, or pick an item with the left stick and press A;
  - you can drag windows;
  - the right stick scrolls.
- Movement goes where you look.
- Snap turn or smooth turn.
- Seated scenes (sofa, bed, car, truck) use your head for looking around.
- Episode 4 only:
  - binoculars and the photo camera show a zoomed picture on a lens in front of your eyes, with the right stick as the zoom;
  - you wipe the dirty binoculars by hand;
  - the flashlight is in your left hand and the held item in your right;
  - an on-screen keyboard opens for the tower's computer;
  - the zombie shooter on the tower's computer is played from the inside, with the shotgun in your right hand (`InsideVR` in the `[ZombieGame]` section turns this off);
  - the end credits play on a fixed cinema screen;
  - control hints show controller buttons.
- Settings are in `BepInEx/config/ftf.vr.cfg` and take effect while the game runs.

## Controls

Controls for Episode 2:

| Controller | Action |
|---|---|
| Left stick | Walk / drive |
| Right stick | Turn (scroll when pointing at a menu) |
| Right trigger | Use / click |
| Right grip | Zoom (truck) |
| A | Jump, get out of the car, get up |
| B | Throw the held item |
| Y | Phone / pause |
| X | Re-centre the view (your height is kept while you duck or kneel; hold for a second to reset the height too) |
| Left stick click | Sprint |
| Right stick click | Crouch |

Controls for Episode 4, where they differ:

| Controller | Action |
|---|---|
| Left stick + A | Pick and confirm in menus and dialogues |
| Right trigger | Use / click, take a photo, wipe the binoculars |
| Right grip (hold) | Raise the binoculars, second use of an item |
| Matchbox in hand | Right grip opens the box, right trigger lights a match and throws it where the hand points |
| Right stick up / down | Zoom while looking through the binoculars or the photo camera |
| Left trigger | Flashlight |
| A | Get up, get out |
| Zombie shooter | Right trigger shoots, right grip reloads, sticks walk and turn, left stick click sprints, Y returns to the computer |

Episode 1 uses different buttons:
- A uses items (game keys E/G);
- B jumps;
- the other buttons are the same.

You can change all of these with `Input.Bindings` in the config.

## Install (Episode 4)

You need the Steam version of **Fears to Fathom - Ironbark Lookout** and a PC VR headset.

1. Download `FearsToFathomVR-Ironbark-Lookout-….zip` from the [latest release](https://github.com/pau1is/fears-to-fathom-vr/releases/latest) and unpack the whole archive into any folder.
2. Close the game and start `Install.cmd`. It finds the game in Steam, copies the mod and downloads the libraries for Meta Horizon Link from Unity's server (50 MB). If Windows shows a warning, choose "More info" and "Run anyway".
3. Play:
   - **Quest over Link:** turn on Link in the headset, leave SteamVR closed and start the game from Steam.
   - **Other headsets:** start SteamVR, then the game. Only a Quest 3 has been tested so far.

To update, run the new version's `Install.cmd`; your settings are kept. `Uninstall.cmd` removes the mod and its settings. The installer only adds files, it changes none of the game's own.

**By hand:** copy everything inside the archive's `game` folder into the game folder. The mod then works through SteamVR only.

If SteamVR is already running, the mod uses it. `Runtime` in the `[VR]` section of the settings file forces `Meta` or `SteamVR`. On a Quest 3 the game runs much smoother without SteamVR.

Episodes 1 and 2 have no ready package yet: see [Install from source](#install-from-source).

## Playing on a flat screen

Add `-vrmode None` to the game's Steam launch options. `-novr` also works. With either option the mod stays inactive and the game runs as normal.

Episodes 2 and 4 also start on a flat screen if SteamVR does not report a headset.

## Install from source

1. Install [BepInEx 5 x64](https://github.com/BepInEx/BepInEx/releases) into the game folder. Start the game once, then quit.
2. Build the plugin and copy it into the game:
   ```
   build.cmd "D:\SteamLibrary\steamapps\common\Fears to Fathom - Episode 2" install
   ```
   You need the .NET Framework 4 `csc.exe`, which comes with Windows. Builds go to `dist\ep1`, `dist\ep2` or `dist\ep4`.
3. Turn on VR in the game (needs Python 3):
   - **Episode 1:** `python -I tools/patch_vr.py "<Episode 1 folder>" path\to\openvr_api.dll`
     - Uses `openvr_api.dll` x64 from [ValveSoftware/openvr](https://github.com/ValveSoftware/openvr) (`bin/win64`).
     - Backups are saved as `*.novr.bak`.
   - **Episodes 2 and 4:** `python -I tools/patch_vr.py "<game folder>" --xr path\to\com.valvesoftware.unity.openvr\Runtime`
     - Uses the `Runtime` folder of the [OpenVR XR plugin](https://github.com/ValveSoftware/unity-xr-plugin/releases) package.
   - **Episode 4 without SteamVR (optional):** also run `python -I tools/patch_vr.py "<game folder>" --meta path\to\com.unity.xr.oculus\Runtime path\to\OVRPlugin.dll`. Use the `Runtime` folder of Unity's Oculus XR plugin 3.4.1 and `Runtime/x64/OVRPlugin.dll` of version 4.5.6. The game then runs directly on Meta Horizon Link.
   - To undo: `python -I tools/patch_vr.py "<folder>" --restore`.
4. Start the game as described above. Episodes 1 and 2 need SteamVR.

`tools/make_release.py` packs the Episode 4 archive for players from the built plugin, the BepInEx zip and the package of the OpenVR XR plugin. The installer is `release/install.ps1`.

## Development notes

- `docs/game-analysis.md`, `docs/game-analysis-ep2.md` and `docs/game-analysis-ep4.md` describe the game code the mod hooks into.
- `tools/dumpil.ps1` dumps the IL of game types using Mono.Cecil from BepInEx.
- `tools/pseudo.cs` prints the game's code as readable pseudo-code (much faster than the IL dump).
- `-vrsim` runs the VR code on the flat screen without a headset. Poses, buttons and screenshots are driven by commands written to `BepInEx/vrsim.txt`; the list is at the top of `src/FTFVR/Track.cs`.
- All `UnityEngine.Input` calls and `Camera.ScreenPointToRay` calls in the game are redirected by a Harmony transpiler (`InputShim`).
  This means the game's own scripts see the controller buttons and the hand ray directly.

---

# На русском

VR-мод для **Fears to Fathom**: полное отслеживание головы и рук (6DOF) и управление контроллерами.

Готовый установщик есть для четвёртого эпизода, **Ironbark Lookout**. Он пройден целиком на Quest 3. Эпизоды 1 (Home Alone) и 2 (Norwood Hitchhike) тоже поддерживаются, но пока только [сборкой из исходников](#install-from-source).

## Установка (эпизод 4)

Нужны Steam-версия **Fears to Fathom - Ironbark Lookout** и VR-шлем, подключённый к компьютеру.

1. Скачайте `FearsToFathomVR-Ironbark-Lookout-….zip` со страницы [последнего релиза](https://github.com/pau1is/fears-to-fathom-vr/releases/latest) и распакуйте архив целиком в любую папку.
2. Закройте игру и запустите `Install.cmd`. Установщик сам найдёт игру в Steam, скопирует мод и скачает с сервера Unity библиотеки для Meta Horizon Link (50 МБ). Если Windows покажет предупреждение, нажмите «Подробнее» и «Выполнить в любом случае».
3. Играйте:
   - **Quest через Link:** включите Link в шлеме, SteamVR не запускайте, запустите игру из Steam.
   - **Другие шлемы:** запустите SteamVR, затем игру. Пока мод проверен только на Quest 3.

**Обновление:** запустите `Install.cmd` из новой версии, настройки сохранятся.

**Удаление:** запустите `Uninstall.cmd`. Он уберёт мод вместе с настройками. Файлы самой игры установщик не меняет, только добавляет свои.

**Установка вручную:** скопируйте всё содержимое папки `game` из архива в папку с игрой. Так мод работает только через SteamVR.

## Управление (эпизод 4)

| Контроллер | Действие |
|---|---|
| Левый стик | Ходьба, в меню и диалогах выбор пункта |
| Правый стик влево / вправо | Поворот |
| Правый стик вверх / вниз | Прокрутка, если луч направлен на меню; приближение в бинокле и фотоаппарате |
| Правый курок | Взять, использовать, нажать; сделать снимок; протереть бинокль |
| Правый грип (держать) | Поднять бинокль, второе действие предмета |
| Левый курок | Фонарик |
| A | Подтвердить выбор, встать, выйти, прыгнуть |
| B | Бросить предмет |
| X | Выровнять вид; если держать секунду, сбросится и высота |
| Y | Телефон, пауза |
| Нажать левый стик | Бег |
| Нажать правый стик | Присесть |

- **Предметы и двери:** наведите на них луч из руки. Если предмет можно использовать, луч станет жёлтым.
- **Спички:** правый грип открывает коробок, правый курок зажигает спичку и бросает её туда, куда направлена рука.
- **Игра про зомби на компьютере вышки:** правый курок стреляет, правый грип перезаряжает, Y возвращает к компьютеру.
- **Ввод текста на компьютере вышки:** экранная клавиатура открывается сама.

## Настройки

Настройки лежат в файле `BepInEx\config\ftf.vr.cfg` в папке с игрой. Он появляется после первого запуска, изменения действуют сразу, без перезапуска игры (кроме `Runtime`).

| Раздел и параметр | Что меняет |
|---|---|
| `[Turn] SnapTurn`, `SnapAngle` | Поворот рывками или плавный, угол рывка |
| `[Graphics] RenderScale` | Чёткость картинки: больше 1 чётче, но медленнее |
| `[Graphics] Performance` | `Original`, `Balanced` или `Fast`: чем дальше по списку, тем быстрее и проще графика |
| `[Input] Bindings` | Назначение кнопок |
| `[VR] Runtime` | `Auto`, `Meta` (только Horizon Link) или `SteamVR` |

## Если что-то не так

- **Игра открылась на мониторе, а не в шлеме.** Включите Link или SteamVR до запуска игры.
- **Quest, а игра запускается через SteamVR.** Закройте SteamVR: если он уже работает, мод выбирает его. Если во время установки не скачались библиотеки Meta, запустите `Install.cmd` ещё раз.
- **Нужно поиграть без VR.** Добавьте в Steam параметр запуска `-vrmode None`.
- **Нашли ошибку?** Напишите в [Issues](https://github.com/pau1is/fears-to-fathom-vr/issues) и приложите файл `BepInEx\LogOutput.log` из папки с игрой.
