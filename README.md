# Fears to Fathom VR

**[Описание и установка на русском](#на-русском)**

A 6DOF VR mod with motion controllers for **Fears to Fathom**, built as a BepInEx 5 plugin.

| Episode | Unity | How VR is turned on |
|---|---|---|
| 1 – Home Alone | 2018.4 | Unity's built-in VR (Oculus and OpenVR) is switched on in the game's data files |
| 2 – Norwood Hitchhike | 2020.3 | The Oculus XR plugin and Valve's OpenVR XR plugin are added; the mod starts one of them itself (the game has no XR Management) |
| 3 – Carson House | 2021.3 | Same as Episode 2 |
| 4 – Ironbark Lookout | 2021.3 | Same as Episode 2 |

One installer covers all four. Every episode runs directly on Meta Horizon Link or through SteamVR. The only headset tested is a Quest 3 over Link:

| Episode | Meta Horizon Link | SteamVR |
|---|---|---|
| 1 | yes, played to the end | yes |
| 2 | yes | yes |
| 3 | yes | not yet |
| 4 | yes, the whole game | yes |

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
- Control hints show controller buttons, in English and Russian.
- Episodes 2 to 4 play the end credits on a fixed cinema screen.
- Episode 3: the shopping basket hangs on your other arm, and the computer with its security cameras floats in front of the chair.
- Episode 4 only:
  - binoculars and the photo camera show a zoomed picture on a lens in front of your eyes, with the right stick as the zoom;
  - you wipe the dirty binoculars by hand;
  - the flashlight is in your left hand and the held item in your right;
  - an on-screen keyboard opens for the tower's computer;
  - the zombie shooter on the tower's computer is played from the inside, with the shotgun in your right hand (`InsideVR` in the `[ZombieGame]` section turns this off).
- Settings are in `BepInEx/config/ftf.vr.cfg` and take effect while the game runs.

## Controls

| Controller | Action |
|---|---|
| Left stick | Walk, drive, ride; pick an item in menus and dialogues |
| Right stick | Turn (scroll when pointing at a menu) |
| Right trigger | Use / click |
| Right grip | Second use of an item (drink), zoom in the truck, night vision of the security cameras |
| Left trigger | Flashlight (Episodes 3 and 4) |
| A | Confirm in menus, get up, get out, jump |
| B | Throw the held item |
| Y | Phone / pause |
| X | Re-centre the view (your height is kept while you duck or kneel; hold for a second to reset the height too) |
| Left stick click | Sprint |
| Right stick click | Crouch |

Only in Episode 4:

| Controller | Action |
|---|---|
| Right trigger | Also takes a photo and wipes the binoculars |
| Right grip (hold) | Raise the binoculars |
| Matchbox in hand | Right grip opens the box, right trigger lights a match and throws it where the hand points |
| Right stick up / down | Zoom while looking through the binoculars or the photo camera |
| Zombie shooter | Right trigger shoots, right grip reloads, sticks walk and turn, left stick click sprints, Y returns to the computer |

Picked-up items are in the left hand in Episodes 1 to 3 and in the right hand in Episode 4 (`Hand` in the `[Items]` section).

You can change the buttons with `Bindings` in the `[Input]` section of the config.

## Install

You need the Steam version of the episode and a PC VR headset.

1. Download `FearsToFathomVR-….zip` from the [latest release](https://github.com/pau1is/fears-to-fathom-vr/releases/latest) and unpack the whole archive into any folder.
2. Close the game and start `Install.cmd`. It finds the episodes in Steam and asks which ones to install the mod into. It also downloads the libraries for Meta Horizon Link from Unity's server (up to 80 MB). If Windows shows a warning, choose "More info" and "Run anyway".
3. Play:
   - **Quest over Link:** turn on Link in the headset, leave SteamVR closed and start the game from Steam.
   - **Other headsets:** start SteamVR, then the game.

To update, run the new version's `Install.cmd`; your settings are kept. `Uninstall.cmd` removes the mod and its settings.

The installer only adds files, with two exceptions. It keeps the originals of both, and `Uninstall.cmd` can put them back:
- **Episode 1:** `globalgamemanagers` and `boot.config` are changed to switch on Unity's VR.
- **Russian translation (optional, Episodes 1 to 3):** it is included, and the installer asks before installing it. It replaces the English texts.

If Steam updates or repairs the game, run `Install.cmd` again.

**By hand (Episodes 2 to 4):** copy everything inside `game\<your episode>` in the archive into the game folder. The mod then works through SteamVR only.

If SteamVR is already running, the mod uses it. `Runtime` in the `[VR]` section of the settings file forces `Meta` or `SteamVR`. On a Quest 3 Episode 4 runs much smoother without SteamVR.

## Playing on a flat screen

Add `-vrmode None` to the game's Steam launch options. The mod then stays inactive and the game runs as normal.

Episodes 2 to 4 also start on a flat screen if no headset is found.

## Install from source

1. Install [BepInEx 5 x64](https://github.com/BepInEx/BepInEx/releases) into the game folder. Start the game once, then quit.
2. Build the plugin and copy it into the game:
   ```
   build.cmd "D:\SteamLibrary\steamapps\common\Fears to Fathom - Episode 2" install
   ```
   You need the .NET Framework 4 `csc.exe`, which comes with Windows. Builds go to `dist\ep1` … `dist\ep4`.
3. Turn on VR in the game (needs Python 3):
   - **Episode 1:** `python -I tools/patch_vr.py "<Episode 1 folder>" path\to\openvr_api.dll`
     - Uses `openvr_api.dll` x64 from [ValveSoftware/openvr](https://github.com/ValveSoftware/openvr) (`bin/win64`).
     - Backups are saved as `*.novr.bak`.
     - Without SteamVR (optional): also copy `package/Plugins/x86_64/OVRPlugin.dll` from Unity's package `com.unity.xr.oculus.standalone` 1.38.4 into `Fears To Fathom_Data\Plugins`.
   - **Episodes 2 to 4:** `python -I tools/patch_vr.py "<game folder>" --xr path\to\com.valvesoftware.unity.openvr\Runtime`
     - Uses the `Runtime` folder of the [OpenVR XR plugin](https://github.com/ValveSoftware/unity-xr-plugin/releases) package.
   - **Episodes 2 to 4 without SteamVR (optional):** also run `python -I tools/patch_vr.py "<game folder>" --meta path\to\com.unity.xr.oculus\Runtime path\to\OVRPlugin.dll`. Use the `Runtime` folder of Unity's Oculus XR plugin (version 1.12.1 for Episodes 2 and 3, 3.4.1 for Episode 4) and `Runtime/x64/OVRPlugin.dll` of version 4.5.6. The game then runs directly on Meta Horizon Link.
   - To undo: `python -I tools/patch_vr.py "<folder>" --restore`.
4. Start the game as described above.

`tools/make_release.py` packs the archive for players from the four built plugins, the BepInEx zip, the package of the OpenVR XR plugin, `openvr_api.dll` and the three translation archives. The installer is `release/install.ps1`. `tools/make_ep1_patch.py` writes the list of bytes it changes in Episode 1.

## Development notes

- `docs/game-analysis.md` (Episode 1), `docs/game-analysis-ep2.md`, `docs/game-analysis-ep3.md` and `docs/game-analysis-ep4.md` describe the game code the mod hooks into.
- `tools/dumpil.ps1` dumps the IL of game types using Mono.Cecil from BepInEx.
- `tools/pseudo.cs` prints the game's code as readable pseudo-code (much faster than the IL dump).
- `-vrsim` runs the VR code on the flat screen without a headset. Poses, buttons and screenshots are driven by commands written to `BepInEx/vrsim.txt`; the list is at the top of `src/FTFVR/Track.cs`.
- All `UnityEngine.Input` calls and `Camera.ScreenPointToRay` calls in the game are redirected by a Harmony transpiler (`InputShim`).
  This means the game's own scripts see the controller buttons and the hand ray directly.

---

# На русском

VR-мод для **Fears to Fathom**: полное отслеживание головы и рук (6DOF) и управление контроллерами.

Мод работает во всех четырёх эпизодах: **Home Alone**, **Norwood Hitchhike**, **Carson House** и **Ironbark Lookout**. Установщик один на всех.

Все эпизоды проверены на Quest 3 через Link без SteamVR; первый и четвёртый пройдены до конца. Через SteamVR проверены эпизоды 1, 2 и 4, эпизод 3 ещё нет.

## Установка

Нужны Steam-версия игры и VR-шлем, подключённый к компьютеру.

1. Скачайте `FearsToFathomVR-….zip` со страницы [последнего релиза](https://github.com/pau1is/fears-to-fathom-vr/releases/latest) и распакуйте архив целиком в любую папку.
2. Закройте игру и запустите `Install.cmd`. Установщик сам найдёт эпизоды в Steam и спросит, в какие поставить мод. Ещё он скачает с сервера Unity библиотеки для Meta Horizon Link (до 80 МБ). Если Windows покажет предупреждение, нажмите «Подробнее» и «Выполнить в любом случае».
3. Играйте:
   - **Quest через Link:** включите Link в шлеме, SteamVR не запускайте, запустите игру из Steam.
   - **Другие шлемы:** запустите SteamVR, затем игру. Пока мод проверен только на Quest 3.

**Обновление:** запустите `Install.cmd` из новой версии, настройки сохранятся. Если Steam обновил или проверил файлы игры, запустите `Install.cmd` ещё раз.

**Удаление:** запустите `Uninstall.cmd`. Он уберёт мод вместе с настройками и вернёт файлы игры, которые менял установщик. Таких файлов два в эпизоде 1 (`globalgamemanagers` и `boot.config`), и ещё те, что заменил русский перевод.

**Установка вручную (эпизоды 2–4):** скопируйте всё содержимое папки `game\<ваш эпизод>` из архива в папку с игрой. Так мод работает только через SteamVR.

## Русский перевод (эпизоды 1–3)

Русский перевод уже лежит в архиве мода, в папке `translation`. Установщик спросит про каждый эпизод, ставить ли его.

- Перевод сделали другие люди: эпизоды 2 и 3 перевёл Flenper. Архивы с переводом включены без изменений.
- Перевод заменяет английский текст, поэтому в меню игры оставьте язык English.
- Нужно свободное место на диске с игрой: до 2 ГБ для эпизода 2 и до 1 ГБ для эпизода 3. Английские файлы сохраняются в папке `FTFVR_backup`.
- При удалении мода `Uninstall.cmd` спросит, убрать ли и перевод.
- Если Windows не сможет распаковать архив, установите 7-Zip и запустите `Install.cmd` ещё раз.

## Управление

| Контроллер | Действие |
|---|---|
| Левый стик | Ходьба, езда; в меню и диалогах выбор пункта |
| Правый стик влево / вправо | Поворот |
| Правый стик вверх / вниз | Прокрутка, если луч направлен на меню; в эпизоде 4 приближение в бинокле и фотоаппарате |
| Правый курок | Взять, использовать, нажать; в эпизоде 4 ещё сделать снимок и протереть бинокль |
| Правый грип | Второе действие предмета (например, выпить); в эпизоде 4 держать, чтобы поднять бинокль |
| Левый курок | Фонарик (эпизоды 3 и 4) |
| A | Подтвердить выбор, встать, выйти, прыгнуть |
| B | Бросить предмет |
| X | Выровнять вид; если держать секунду, сбросится и высота |
| Y | Телефон, пауза |
| Нажать левый стик | Бег |
| Нажать правый стик | Присесть |

- **Предметы и двери:** наведите на них луч из руки. Если предмет можно использовать, луч станет жёлтым.
- **Предмет в руке:** в эпизодах 1–3 он в левой руке, в эпизоде 4 в правой. Меняется в настройках: `[Items] Hand`.

Только в эпизоде 4:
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
