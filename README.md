# HP2 ShiftLight

[下载换挡仪表自动更新包 / Download the ShiftLight updater](https://github.com/SamMontreal/HP2-Timelapse-Clouds/archive/refs/heads/auto-update.zip)

完整解压后双击 `HP2-UpdateAndPlay.exe`，首次选择游戏目录。以后从游戏目录运行同名程序即可更新仪表并启动游戏。在线更新只处理换挡仪表，保留已安装的体积云模组。

Extract the bundle and open `HP2-UpdateAndPlay.exe`. On first use, select the HP2 game directory. Subsequent launches from that directory update ShiftLight and start the game. The updater leaves installed cloud mods untouched.

An external driving HUD and gear advisor for the PS2 recompilation of Need for Speed: Hot Pursuit 2 on Windows x64. Works with the Windows recompilation and the Timelapse Clouds launcher. ShiftLight 1.8.8 shows the current gear, shift advice, lateral G and helicopter attack warnings.

[Download for Windows](https://raw.githubusercontent.com/SamMontreal/HP2-ShiftLight/windows-v1.8.8/HP2-ShiftLight-v1.8.8-Windows-x64.zip) · [中文使用说明](README.zh-CN.txt)

During driving, the bottom panel displays a half-second average of lateral load. The gear bar follows the left rear lamp in chase view and filters out short vertical bumps. Version 1.8.8 removes the bouncing line between the bar and the car. All overlays pass clicks through to the game and close with the session.

## Install and play

1. Extract the Windows ZIP alongside the game's `speed.exe`.
2. Run `Play-HP2-ShiftLight.cmd` to launch the game and the dashboard together. If `Play-Volumetric-Clouds.cmd` is installed, this launcher uses it. To attach to a running game, launch `HP2-ShiftLight.exe` directly.
3. The current gear stays on the left inside the bar. Its right side shows a red upward triangle for an upshift or a green downward triangle for a downshift.

## How it chooses a gear

The advisor reads the local player's nine-point torque curve, gear ratios, throttle and clutch state. At the same road speed, it compares engine torque multiplied by gear ratio in each adjacent gear. The high-RPM crossover where the next gear takes over sets the shift point. If the current gear still pulls harder, the target is 75 RPM below the game's fuel cut. This calculation assumes an engaged clutch and grip at the driven wheels. [High Performance Academy, Gear Changes](https://www.hpacademy.com/courses/professional-motorsport-data-analysis/acceleration-and-gearing-gear-changes)

Under steadily rising load the advisor can lead the target by up to 120 ms, capped at 180 RPM.

The advisor checks expected wheel force after clutch engagement when choosing a lower gear.

The lateral G bar shows a half-second average in the direction of felt load. L and R mark direction. The bar reaches full width at 2 G on each side.

## Hot Pursuit air warning

When a helicopter commits to an attack against the local racer, its silhouette and weapon icon follow the aircraft. The panel uses the silver of HP2's helicopter icon and the colors of its weapon markings. The border and leader are pursuit gold before an attack and danger red during it. The weapon slot shows a missile, a flame-marked barrel, two barrels or a spike strip. The warning clears when the aircraft leaves the picture or the attack ends. [Artwork credits](art/HudCredits.txt)

## Build

Run `build.cmd` on 64-bit Windows with the .NET Framework 4.x C# compiler installed. The resulting `HP2-ShiftLight.exe` belongs next to the game's `speed.exe`. The Windows ZIP includes the launcher and all build sources in `HP2-ShiftLight-Source`. Keep the `art` folder next to `build.cmd` when rebuilding. The game is distributed separately.

