# RK3588 阶段 0 采集

在独立分支运行，所有生成文件放在主工程的 `.codex/rk3588-stage0/` 内。Python 3.11+，仅标准库。先设置 PowerShell 的 `$cache`、`$aar` 和 `$game` 为该目录、实际 AAR 和隔离游戏工程路径。

```powershell
py -3 -B -m unittest discover -s tools/test/stage0 -p "test_*.py" -v
py -3 -B tools/test/stage0/baseline.py --run "$cache/runs/A0-001" --aar $aar --game $game
```

每次用新的运行目录。用已获授权的目标板执行 `adb -s <serial> shell pm path <宿主包名>`，将它返回的 base 和所有拆分 APK 按文件名分别取到该轮的本地目录。重新建立一轮清单时加 `--installed <base路径> <split路径> ...`。诊断版另加 `--variant A0d`。五项 SHA-256 比较的是历史 A0，A0d 的诊断库应有新的构建哈希，核对安装包和自己生成的 AAR 是否一致。重复载荷相互冲突会中止，缺失和变更逐项记录。索引本身的字节差异和索引条目的包含关系分开核对。多份包缓存不能默认选第一份。

清单不会自动批准基线。设备固件、驱动、实际加载的库与运行后端、片段、网络、功耗、温度等需附同一轮证据。不要保存口令、摄像机 URL、客户影像或上传 APK。空 CSV 是采集模板。未采到的数据保持空缺。
