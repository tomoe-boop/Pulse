// Presentation only. Sensor IDs, raw readings, control messages and stored
// profiles remain independent of the selected language.
const english=new Map(`Мониторинг компьютера|PC monitor
Демонстрация|Demo
Не подтверждена поддержка регулировки процессором или прошивкой.|CPU or firmware support for tuning was not confirmed.
Настройки изменились вне Pulse. Повторите проверку после перезапуска.|External changes detected. Restart Pulse and check again.
Сдвиги ядер различаются. Общая регулировка отключена.|Different core offsets detected. All-core adjustment disabled.
Intel требует штатного режима напряжения и множителя.|Intel requires default voltage and ratio modes.
Топология ядер отличается от профиля Vermeer с одним CCD.|Core topology differs from the single-CCD Vermeer profile.
SMU не подтвердил чтение сдвига ядра.|SMU could not confirm the core offset.
Процессор не подтвердил изменение.|The CPU did not confirm the change.
PawnIO не подтвердил операцию. Проверьте драйвер, права и поддержку BIOS.|PawnIO did not confirm the operation. Check driver, privileges and BIOS support.
Проверьте доступ к встроенному регулятору или установленной утилите. Данные датчика показаны отдельно.|Check access to built-in controls or the installed utility. Sensor readings are shown separately.
Для этого ЦП нет встроенного профиля. Не найден Ryzen Master CLI.|No built-in profile for this CPU. Ryzen Master CLI missing.
Центральный процессор|Central processor
Видеокарта не найдена|No GPU detected
Физическая память|Physical memory
ОЗУ · напряжение по SMBIOS|RAM · SMBIOS voltage
Пик температуры ядер и кристалла|Hottest CPU junction this sample
Датчики оборудования|Hardware sensors
Диски|Drives
Плата|Motherboard
Ошибка проверки PawnIO|Could not check PawnIO
Кулеры|Fans
Нужны один определённый ЦП и права администратора.|Requires a single identified processor and administrator access.
Windows · доля занятого времени|Windows · busy time
Windows · оценка частоты|Windows · estimated clock
LibreHardwareMonitor · средняя по ядрам|LibreHardwareMonitor · core average
Свободно памяти|Available memory
Температуры доступны|Temperatures available
Источники показаний указаны в конфигурации.|See configuration for the sensor sources.
Нет доступа к сведениям об установке|Cannot read installation details
Очистка ОЗУ доступна только в Windows.|RAM cleanup requires Windows.
Очистка ОЗУ уже выполняется.|RAM cleanup already in progress.
Не удалось проверить учётную запись Windows.|Could not verify the Windows account.
Не удалось измерить доступную память.|Could not measure available memory.
Windows не удалось сократить использование ОЗУ.|Windows could not reduce RAM usage.
Не удалось завершить очистку ОЗУ.|Could not complete RAM cleanup.
Не удалось запустить мониторинг. Перезапустите Pulse.|Could not start monitoring. Restart Pulse.
Нужен работающий мониторинг.|Monitoring must be active.
Ошибка датчиков. Запрос отменён.|Sensor error. Request cancelled.
мкВ|µV
Некорректный диапазон драйвера.|Invalid driver range.
Защита Pulse исключает доступные изменения.|No changes are within the Pulse safety limits.
Для подключения сбросьте активные настройки и проверьте поддержку ЦП.|Reset active settings and check CPU support before connecting.
Нужна свежая температура ЦП ниже 80 °C.|A recent CPU reading below 80 °C is required.
Нет допустимого диапазона изменения напряжения.|No valid voltage adjustment range available.
подключён. Изменений пока нет. Доступно только снижение и возврат к исходному значению.|connected. No changes yet. You can only lower the value or restore its original setting.
Интерфейс управления недоступен. Проверьте версию и состояние утилиты производителя.|Control unavailable. Check your vendor utility version and status.
Нет настроек для сравнения.|No settings to compare.
Регулятор недоступен.|Control unavailable.
— изменился план или источник питания. Перезапустите Pulse.|— the power plan or source changed. Restart Pulse.
Недопустимый параметр или значение.|Invalid setting or value.
— высокая температура или нет свежих показаний.|— high temperature or no recent readings.
Сменился план или источник питания. Перезапустите Pulse.|Power plan or source changed. Restart Pulse.
Настройка изменилась вне Pulse. Перезапустите приложение.|Setting changed outside Pulse. Restart the app.
Данные температуры ЦП устарели во время проверки.|CPU temperature data became stale during verification.
Драйвер изменил настройку.|The driver changed the setting.
Уставка прочитана повторно. Vcore зависит от нагрузки.|The setpoint was read back. Vcore depends on load.
Стороннее изменение напряжения.|External voltage change.
Изменено вне Pulse. Перезапустите приложение.|Changed outside Pulse. Restart the app.
изменена вне Pulse, пропускаем. Перезапустите Pulse.|changed outside Pulse, skipping. Restart Pulse.
Сброс не подтверждён.|Reset unconfirmed.
Профиля пока нет|No profile yet
Конфигурация ПК изменилась. Профиль недоступен.|Hardware configuration changed. Profile unavailable.
Регуляторы или диапазоны изменились. Профиль недоступен.|Controls or ranges changed. Profile unavailable.
Сохранённый профиль|Saved profile
Не удалось прочитать профиль|Could not read the profile
Неизвестная версия AMD Overdrive.|Unknown AMD Overdrive version.
Сначала выберите ручной режим в AMD Software.|Select manual mode in AMD Software first.
Не определён индекс видеокарты AMD.|Could not identify the AMD GPU index.
Драйвер не предоставляет AMD Overdrive 8.|Driver does not provide AMD Overdrive 8.
Значение вне диапазона AMD.|Outside AMD range.
Максимум ядра|Maximum core clock
Максимум памяти|Maximum memory clock
Цель охлаждения|Cooling target
Лимит напряжения|Voltage limit
AMD Overdrive 8 недоступен.|AMD Overdrive 8 unavailable.
Неизвестен источник питания.|Unknown power source.
Недопустимый процент.|Invalid percentage.
Укажите 0 (авто) или от 100 до 6500 МГц.|Set 0 (auto) or 100 to 6500 MHz.
Лимит частоты ЦП|CPU clock limit
План Windows · от сети|Windows plan · plugged in
План Windows · от батареи|Windows plan · battery
План Windows —|Windows plan —
Кулеры GPU|GPU fans
Кулер ЦП|CPU fan
Обдув ОЗУ|RAM cooling
Нужны показания температуры ниже порога защиты.|Temperature readings below the safety threshold are required.
Скорость кулеров не подтверждена датчиком.|Fan speed not confirmed by the sensor.
Проверьте температуру и текущую скорость.|Check temperature and current speed.
Проверьте температуру и текущую скорость. Снижать автоматическую скорость нельзя.|Check temperature and current speed. Speed cannot be set below the automatic value.
Эта версия службы Intel XTU несовместима с Pulse.|This Intel XTU service version is incompatible with Pulse.
Не найдены компоненты службы Intel XTU. Доступна ручная настройка в утилите.|Intel XTU service components missing. Manual tuning is available in the utility.
Служба XTU отклонила подключение.|The XTU service refused the connection.
Служба Intel XTU отклонила запрос или недоступна.|The Intel XTU service rejected the request or is unavailable.
Для выбранной видеокарты нет совместимого интерфейса NVIDIA NVML.|No compatible NVIDIA NVML interface for this GPU.
Только показания датчика. Прямая установка напряжения через публичные NVML и NVAPI недоступна.|Sensor readings only. Public NVML and NVAPI do not provide direct voltage control.
Только чтение. В драйвере нет nvmlDeviceSetTemperatureThreshold.|Read-only. Driver lacks nvmlDeviceSetTemperatureThreshold.
Доступность записи проверяется при применении.|Write access is checked when applying.
драйвер отказал в доступе|driver denied access
некорректное значение|invalid value
Сеанс NVML уже запущен.|NVML session already active.
Кулерами уже управляет другая программа.|Another app is controlling the fans.
Смещение частоты ядра|Core clock offset
Смещение частоты памяти|Memory clock offset
Эта версия NVIDIA NVML не поддерживает функцию|This NVIDIA NVML version does not support
Не удалось загрузить nvml.dll из System32. Проверьте драйвер NVIDIA.|Could not load nvml.dll from System32. Check the NVIDIA driver.
Найдено несколько одноимённых видеокарт NVIDIA. Выбор неоднозначен.|Multiple NVIDIA GPUs have the same name. Cannot select one reliably.
NVML не удалось сопоставить выбранную видеокарту.|NVML could not match the selected GPU.
Сеанс NVML завершён.|NVML session ended.
Драйвер NVIDIA не сообщил допустимый диапазон регулировки.|The NVIDIA driver did not report the adjustment range.
Значение вне диапазона, разрешённого драйвером NVIDIA.|Outside the range allowed by the NVIDIA driver.
Нет точного диапазона мощности в ваттах.|No precise power range in watts.
Проверьте режимы всех кулеров в драйвере.|Check all fan modes in the driver.
Неверная скорость.|Invalid speed.
Нельзя снизить автоматическую скорость.|Cannot reduce automatic fan speed.
NVML не сообщил допустимую целевую температуру.|NVML did not report the allowed temperature target.
Целевая температура|Target temperature
библиотека не инициализирована|library not initialized
драйвер отклонил параметр или режим работы|driver rejected the setting or operating mode
эта видеокарта или драйвер не поддерживает операцию|operation unsupported by this GPU or driver
недостаточно прав. Перезапустите Pulse от имени администратора|insufficient privileges. Restart Pulse as administrator
устройство не найдено|device not found
недостаточный размер буфера|buffer too small
ошибка питания видеокарты|GPU power error
драйвер NVIDIA не загружен|NVIDIA driver not loaded
истекло время ожидания ответа|response timed out
функция недоступна в этой версии драйвера|feature unavailable in this driver version
связь с видеокартой потеряна|GPU connection lost
видеокарте требуется перезапуск|GPU requires a restart
несовместимая версия библиотеки или драйвера|incompatible library or driver version
видеокарта занята|GPU busy
недостаточно ресурсов|insufficient resources
данные недоступны|data unavailable
частота не поддерживается|unsupported clock
устройство не готово|device not ready
ошибка драйвера NVIDIA|NVIDIA driver error
Не найден работающий драйвер Ryzen Master V20. Pulse не устанавливает драйверы.|No active Ryzen Master V20 driver found. Pulse does not install this driver.
Нет AMD Ryzen Master CLI. Обычная версия Ryzen Master может не включать этот компонент. Доступна ручная настройка в утилите.|AMD Ryzen Master CLI missing. Standard Ryzen Master installations may omit it. Manual tuning is available in the utility.
Ryzen Master CLI не запустился.|Ryzen Master CLI could not start.
Ryzen Master CLI не ответил. Проверьте настройки в утилите.|Ryzen Master CLI did not respond. Check the utility settings.
Ошибка Ryzen Master CLI. Проверьте доступ и режим процессора.|Ryzen Master CLI error. Check access and CPU mode.
Не найдена папка Program Files.|Program Files folder missing.
Не удалось подтвердить подпись или путь компонента производителя.|Could not verify the vendor component signature or path.
Ryzen Master CLI отклонил запрос. Проверьте драйвер, режим и ограничения BIOS.|Ryzen Master CLI rejected the request. Check the driver, mode and BIOS limits.
Для регулировки P0 нужен уже активный режим Manual в Ryzen Master. Pulse не меняет режим ЦП.|P0 adjustment requires Ryzen Master to already be in Manual mode. Pulse does not switch CPU modes.
Нет однозначного значения напряжения P0 от Ryzen Master.|No unambiguous P0 voltage reading from Ryzen Master.
Неподдерживаемое значение или шаг P0.|Unsupported P0 value or step.
Напряжение P0 меняется автоматически.|P0 voltage changes automatically.
Недопустимый запрос P0 или устарели данные температуры.|Invalid P0 request or stale temperature data.
Напряжение ЦП · P0|CPU voltage · P0
XTU не подтвердил параметр Core Voltage Offset.|XTU did not confirm Core Voltage Offset.
XTU не разрешает отрицательное смещение.|XTU does not allow a negative offset.
Не удалось определить единицы смещения XTU.|Could not determine XTU offset units.
Исходное смещение XTU вне диапазона Pulse.|Initial XTU offset outside the Pulse range.
Диапазон XTU изменился.|XTU range changed.
Смещение вне диапазона или устарели данные температуры.|Offset outside range or stale temperature data.
Смещение ядра ЦП|CPU core offset
Служба XTU не предоставила параметры Core Voltage Offset.|XTU service did not provide Core Voltage Offset parameters.
XTU настроен на восстановление при загрузке. Изменение сеанса недоступно.|XTU is set to restore settings at startup. Session changes unavailable.
XTU заблокировал изменение напряжения. Pulse не отключает защиту процессора.|XTU blocked the voltage change. Pulse keeps CPU protection enabled.
Настройки XTU изменились вне Pulse.|XTU settings changed outside Pulse.
XTU не подтвердил отдельное изменение смещения без перезагрузки.|XTU could not confirm a standalone offset change without a restart.
Нет свежей безопасной температуры ЦП.|No recent safe CPU temperature reading.
Служба XTU отказала в применении.|The XTU service rejected the change.
Не удалось проверить доступ (код|Could not verify access (code
Нет температуры|No temperature reading for
ожидалось|expected
считано|read
Запрошено|Requested
получено|received
AMD Overdrive 8 — ошибка драйвера|AMD Overdrive 8 — driver error
Нет показаний за этот период|No readings for this period
Ожидание показаний|Waiting for readings
мкСм|µS
Окно закрыто|Window closed
Для чтения датчиков откройте Pulse.exe в Windows.|Open Pulse.exe in Windows for sensor readings.
По принципу|Inspired by
потоков|threads
Ошибка чтения датчиков. Повторяем опрос…|Sensor read error. Retrying…
Не удалось сохранить настройки. Они будут действовать до закрытия Pulse.|Could not save settings. They will remain active until Pulse exits.
WebGL 2 недоступен. Проверьте драйвер и аппаратное ускорение WebView2.|WebGL 2 unavailable. Check your driver and WebView2 hardware acceleration.
Драйвер не смог собрать шейдер теста.|The driver could not compile the shader.
Разрешение недоступно.|Resolution unavailable.
Не удалось выделить буфер видеокарты.|GPU buffer allocation failed.
Ошибка WebGL или потеря связи с видеокартой.|WebGL error or GPU connection lost.
Предыдущий кадр ещё не завершён.|Previous frame still in progress.
Не удалось проверить завершение кадра.|Frame verification unavailable.
Видеокарта не подтвердила кадр.|GPU did not confirm the frame.
Проверьте доступ службы XTU к смещению напряжения ядра.|Check XTU service access to the core voltage offset.
Для прямой записи нужны Ryzen Master CLI и ручной режим P0.|Direct control requires Ryzen Master CLI and manual P0 mode.
Высокая температура или нет показаний датчика.|High temperature or sensor unavailable.
Сначала повторите сброс. Состояние оборудования не подтверждено.|Reset again first. Hardware state is unconfirmed.
Проверено настроек|Settings verified
Все значения совпадают.|All values match.
Изменений нет.|No changes.
Подтверждено настроек|Settings confirmed
Профиль сохранён.|Profile saved.
Настройки применены, но сохранить профиль не удалось.|Settings applied, but the profile could not be saved.
Изменения отменены.|Changes cancelled.
Откат не подтверждён. Повторите сброс и проверьте настройки вручную.|Rollback unconfirmed. Reset again and verify manually.
Исходные настройки восстановлены. Для кулеров запрошен автоматический режим.|Original settings restored. Automatic fan control requested.
Защита Pulse вернула исходные параметры защищаемых устройств из-за перегрева или потери показаний.|Pulse restored protected devices due to high temperature or lost readings.
Только Pulse|Pulse only
Без изменения|No change
Изменение|Change
Обработано приложений|Apps processed
Приложений|Apps
дочерних процессов|child processes
Повторный замер недоступен.|Follow-up reading unavailable.
Не удалось очистить ОЗУ. Повторите попытку позже.|Could not clean RAM. Try again later.
демо|demo
Разделы|Pages
Обзор системы|System overview
Обзор|Overview
Датчики|Sensors
Разгон|Tuning
Стресс-тест|Stress test
Система|System
Настройки|Settings
Язык|Language
Подключение|Connecting
Мониторинг|Monitoring
Деморежим|Demo
Демо|Demo
Пауза|Paused
пауза|paused
Приостановить|Pause
Продолжить|Resume
Время работы|Uptime
Сохранить отчёт|Save report
Сохранить показания всех датчиков в CSV|Save all readings as CSV
Очистить ОЗУ|Clean RAM
Очистка ОЗУ|RAM cleanup
Занято памяти|Memory used
Занято на паузе|Used when paused
Расширенная очистка|Extended cleanup
Включить фоновые процессы свёрнутых приложений, например вкладки браузера.|Include background processes from minimized apps, such as browser tabs.
Windows попробует освободить часть памяти Pulse и ваших свёрнутых приложений. Программы останутся открытыми. Эффект временный. При возврате в приложения возможна небольшая задержка.|Windows will try to reclaim memory from Pulse and minimized apps. Apps stay open. The effect is temporary and switching back may take slightly longer.
Очистка доступна только в приложении Pulse для Windows.|RAM cleanup is available in Pulse for Windows.
Очистка…|Cleaning…
Скрыть|Hide
Закрыть|Close
Отмена|Cancel
Все датчики|All sensors
Процессор (CPU)|Processor (CPU)
Оперативная память (ОЗУ)|Memory (RAM)
Процессор|Processor
Оперативная память|Memory
Видеокарта|Graphics card
Накопители|Storage
Материнская плата|Motherboard
Сеть|Network
Датчик ЦП|CPU sensor
Датчик ОЗУ|RAM sensor
Датчик|Sensor
Открыть датчики|Open sensors
Определяем устройство…|Detecting device…
Нет данных об устройстве|Device information unavailable
Нет данных|No data
Почему нет показаний?|Why is there no reading?
История показаний|Reading history
История|History
Период графика|Chart range
Сейчас|Now
Температура|Temperature
Нагрузка|Load
Частота|Clock
Мощность|Power
Занято|Used
Свободно|Free
свободно|free
Приём|Download
Отправка|Upload
Сведения о дисках|Drive details
Ещё дисков|More drives
Диск|Drive
Локальные диски не найдены|No local drives found
Идёт поиск дисков…|Finding drives…
Оценка ОС|OS estimate
Средняя частота|Average clock
Максимум среди ядер|Peak core clock
Средняя эффективная частота|Average effective clock
Средняя эффективная|Average effective
Средняя частота ядер|Average core clock
Оценка частоты Windows|Windows clock estimate
оценка частоты|clock estimate
средняя по ядрам|core average
Поиск по датчикам|Search sensors
Группа датчиков|Sensor group
Сбросить мин/макс|Reset min/max
Минимум|Minimum
Максимум|Maximum
Нет доступных показаний|No readings available
Ядро|Core
Напряжение|Voltage
Ток|Current
Вентилятор процессора|CPU fan
Вентилятор|Fan
Регулировка|Control
Скорость|Speed
Объём|Capacity
Энергия|Energy
Занято места|Space used
Нагрузка ОЗУ|RAM load
Нагрузка ЦП|CPU load
Нагрузка ГП|GPU load
доля занятого времени|busy time
Управление оборудованием|Hardware controls
Загрузить профиль|Load profile
Проверить|Verify
Для изменения множителя ЦП и параметров ОЗУ в BIOS / UEFI нужна перезагрузка. Pulse не перезагружает ПК автоматически.|Changing the CPU multiplier or RAM settings in BIOS / UEFI requires a restart. Pulse will not restart the PC automatically.
Проверяем возможности оборудования…|Checking hardware capabilities…
Запустить от администратора|Run as administrator
Изменения потребуют подтверждения. Сброс вернёт исходные настройки.|Confirm changes before applying. Reset restores original settings.
Сбросить по умолчанию|Reset to defaults
Применить|Apply
Авто|Auto
Скорость кулеров|Fan speed
Частота ядра|Core clock
Частота памяти|Memory clock
Лимит температуры|Temperature limit
Лимит мощности|Power limit
Скорость кулера|Fan speed
Рабочая частота|Clock speed
Макс. состояние ЦП|Max CPU state
Скорость обдува|Fan speed
Смещение напряжения|Voltage offset
Проверить доступ к напряжению|Check voltage access
Сравнить|Compare
По данным датчиков|Sensor reading
Есть изменения|Unsaved changes
Готово|Ready
До изменения|Previous
Демонстрационный профиль|Demo profile
Текущий компьютер|This PC
Состояние неизвестно. Повторите сброс.|Unknown state. Try resetting again.
Не поддерживается|Unsupported
Нет доступных регуляторов|No available controls
Доступно|Available
Проверьте настройки|Check settings
Настройки активны|Settings active
Крестик свернёт Pulse в трей. Чтобы вернуть исходные настройки и выйти, откройте меню значка Pulse.|Closing the window minimizes Pulse to the tray. Use its tray menu to restore settings and exit.
Для ГП, напряжения ЦП и кулеров нужны свежие показания температуры. Пределы и сброс привязаны к началу сеанса. После проверки Pulse сохранит профиль.|GPU, CPU voltage and fans require current temperatures. Limits and reset use session defaults. Pulse saves the profile after verification.
Проверяем доступ к напряжению…|Checking voltage access…
Сверяем настройки…|Verifying settings…
Ждём подтверждения…|Waiting for confirmation…
Ошибка связи|Connection error
Профиль загружен|Profile loaded
Значения совпадают|Values match
Проверьте значения и нажмите «Применить».|Review values and click Apply.
Сохранённые значения уже выбраны.|Saved settings already selected.
применено|applied
Сброшено|Reset
Деморежим. Настройки оборудования не меняются.|Demo mode. Hardware settings will remain unchanged.
Проверяем поддержку…|Checking support…
Проверка…|Checking…
Сброс замера|Clear reference
Зафиксировать текущее напряжение. Сравнивайте при одинаковой нагрузке.|Record current voltage. Compare under the same load.
Исходный датчик недоступен|Original sensor unavailable
Было|Before
Разница|Difference
По датчику|Sensor
Настраивается в BIOS / UEFI платы.|Configure in your motherboard BIOS / UEFI.
Для проверки разъёмов нужны права администратора.|Administrator rights are needed to check headers.
Не найден однозначно определённый канал PWM с обратной связью.|No unique PWM channel with feedback found.
Драйвер не предоставляет поддерживаемый регулятор.|The driver does not expose a supported control.
Процессор не поддерживает ручную настройку Vcore через Ryzen Master.|This CPU does not support manual Vcore through Ryzen Master.
Процессор не поддерживает настройку напряжения через Intel XTU.|This CPU does not support voltage tuning through Intel XTU.
Управление недоступно. Поддержка изменения напряжения не подтверждена.|Controls unavailable. Voltage support has not been confirmed.
Устройство|Device
Режим нагрузки|Workload
Нагрузка на процессор|CPU stress test
Проверка памяти|RAM stress test
Нагрев|Heat
Сверка результатов|Error checking
Длительность|Duration
Объём ОЗУ|RAM size
Единицы памяти|Memory units
свободной|available
Циклы|Cycles
Потоки|Threads
Запустить тест|Start test
Остановить|Stop
Сохранить отчёт|Save report
Проверять GitHub при запуске|Check GitHub at startup
Проверить обновления|Check for updates
Температура ЦП|CPU temperature
Температура ОЗУ|RAM temperature
Цикл|Cycle
Этап|Pattern
Ошибки|Errors
Запустить нагрузку?|Start stress test?
Сохраните работу. Нагрузка может вызвать нагрев или сбой нестабильной системы. Проверьте охлаждение и не оставляйте ПК без присмотра.|Save your work. Heavy load can cause overheating or crashes on unstable systems. Check cooling and keep the PC under supervision.
Тест остановится по Esc, при сворачивании, выходе из вкладки, перегреве или потере данных о температуре.|The test stops on Esc, minimizing the window, leaving this tab, overheating or loss of temperature readings.
Запустить|Start
Запуск…|Starting…
Тест идёт|Running
Завершено|Completed
Остановлено|Stopped
Нет нового замера ЦП. Проверьте обновление датчиков.|No new CPU reading. Check sensor updates.
Нет температуры ЦП. Проверьте PawnIO и права администратора.|CPU temperature unavailable. Check PawnIO and administrator rights.
Нужны свежие показания температуры ЦП.|A recent CPU temperature reading is required.
Достигнут предел температуры ЦП.|CPU temperature limit reached.
Достигнут предел температуры ОЗУ.|RAM temperature limit reached.
Потерян датчик ОЗУ.|RAM temperature sensor lost.
Недостаточно свободной памяти. Уменьшите объём.|Not enough free memory. Reduce the size.
Ошибка вычислений или запуска потока.|Computation or worker startup failed.
Потеряна связь с окном.|Lost connection to the window.
Проверьте параметры теста и мониторинг.|Check the test settings and monitoring.
Достигнут лимит времени.|Time limit reached.
Датчик ОЗУ недоступен. Контроль нагрева только по ЦП.|RAM temperature unavailable. Only CPU temperature is monitored.
Предпросмотр. Для запуска откройте Pulse.exe в Windows.|Preview only. Open Pulse.exe on Windows to run this test.
Возобновите мониторинг, чтобы запустить тест.|Resume monitoring to start the test.
Предпросмотр|Preview
Число завершённых рендеров в секунду|Completed frames per second
Разрешение|Resolution
Показания за последнюю минуту|Last minute of readings
Огненный тор|Fire torus
Непрерывная нагрузка|Continuous load
Стабильность|Stability
Плазма|Plasma
Сверка вычислений|Verify calculations
3D-бенчмарк|3D benchmark
Неоновый тоннель|Neon tunnel
Пролёт и замер FPS|Fly-through and FPS
Горячая точка|Hotspot
горячая точка|hotspot
память|memory
Автостоп|Auto-stop
Окно скрыто.|Window hidden.
Нет прямого показания температуры ГП.|Direct GPU temperature unavailable.
Невозможно однозначно определить видеокарту для контроля температуры.|Cannot uniquely identify the GPU for thermal monitoring.
Изменилась видеокарта.|GPU changed.
Нет свежих показаний датчиков ГП.|No recent GPU readings.
Температура ГП достигла|GPU temperature reached
Горячая точка достигла|Hotspot reached
Видеопамять достигла|VRAM reached
Потерян датчик горячей точки.|Hotspot sensor lost.
Потерян датчик видеопамяти.|VRAM sensor lost.
Сохраните работу перед запуском. Остановить тест можно клавишей Esc.|Save your work before starting. Press Esc to stop.
ГП не подтвердил кадр за 3 секунды.|GPU did not finish a frame in 3 seconds.
Результат ГП отличается от расчёта ЦП.|GPU result differs from the CPU reference.
Недостаточно данных.|Insufficient data.
WebView2 не подтвердил аппаратный рендеринг на выбранной карте.|WebView2 could not confirm hardware rendering on this GPU.
Подготовка первого кадра…|Preparing first frame…
Потеряно соединение с ГП.|Connection to GPU lost.
Остановлено вручную|Stopped manually
Вы вышли из теста|Left the test
Окно свёрнуто|Window minimized
Мониторинг приостановлен|Monitoring paused
Проверьте настройки оборудования|Check hardware settings
проверок|checks
ошибок|errors
кадр|frame
кадра|frames
кадров|frames
пик|peak
Конфигурация|Configuration
Доступ к датчикам|Sensor access
Компьютер|Computer
Операционная система|Operating system
Версия Windows|Windows version
Ядра / потоки|Cores / threads
Видеоадаптер|Graphics adapter
Модули памяти|Memory modules
напряжение по SMBIOS|SMBIOS voltage
Права доступа|Permissions
Администратор|Administrator
Обычный пользователь|Standard user
Драйвер PawnIO|PawnIO driver
Частота ЦП|CPU clock
Основной ГП|Primary GPU
Память|Memory
Нет показаний|No readings
Модель не определена|Unknown model
В конфигурации указаны датчики, с которых Pulse получил температуру. Для ОЗУ показано максимальное текущее значение среди доступных модулей.|Configuration lists the temperature sources. RAM shows the hottest available memory module.
Если нужен PawnIO, откройте pawnio.eu и нажмите Download Now. Установите официальную подписанную версию, затем перезапустите Pulse. Доступ к драйверу может потребовать прав администратора.|If you need PawnIO, open pawnio.eu and click Download Now. Install the signed release and restart Pulse. Driver access may require administrator privileges.
Прочерк означает, что нет показания. Некоторые модули памяти не оснащены термодатчиком. При наличии данных Pulse также использует показания запущенных LibreHardwareMonitor и Open Hardware Monitor.|A dash means no reading. Some memory modules lack temperature sensors. Pulse can also read data from running LibreHardwareMonitor and Open Hardware Monitor instances.
Нужно обновление|Update required
Доступен|Available
Нет доступа|Access denied
Установлен, устройство недоступно|Installed, device unavailable
Не найден|Not found
Нет температуры ЦП и ОЗУ|CPU and RAM temperatures unavailable
Нет температуры ЦП|CPU temperature unavailable
Нет температуры ОЗУ|RAM temperature unavailable
Сайт PawnIO|PawnIO website
Открыть официальный сайт pawnio.eu|Open the official pawnio.eu site
Перезапустить Pulse|Restart Pulse
Перезапустить от администратора|Restart as administrator
При перезапуске история текущего сеанса будет сброшена|Restarting clears the current session history
Установите официальную подписанную версию PawnIO и перезапустите Pulse. Драйвер нужен для прямого доступа к датчикам.|Install the official signed version of PawnIO and restart Pulse. The driver is required for direct sensor access.
Windows ограничивает доступ к PawnIO. Перезапустите Pulse от имени администратора.|Windows restricts access to PawnIO. Restart Pulse as administrator.
Windows не даёт доступ к PawnIO даже с правами администратора. Проверьте установку подписанного драйвера.|Windows denies access even as administrator. Check the signed driver installation.
PawnIO зарегистрирован, но устройство недоступно. Завершите установку и перезагрузите Windows. Если это не помогло, обновите драйвер.|PawnIO is registered but unavailable. Complete the installation and restart Windows. Update the driver if needed.
Не удалось проверить состояние PawnIO. Проверьте установку драйвера и перезапустите Pulse.|Cannot check PawnIO. Check the driver installation and restart Pulse.
PawnIO доступен|PawnIO available
Перезапустите Pulse, чтобы заново подключить датчики.|Restart Pulse to reconnect sensors.
Поиск датчиков ОЗУ|Finding RAM sensors
Подождите несколько секунд, пока Pulse проверяет модули памяти.|Wait while Pulse checks the memory modules.
Драйвер доступен.|Driver available.
Процессор или плата не передают температуру ЦП.|CPU temperature not reported by the processor or board.
У модулей памяти может не быть термодатчика или плата не даёт к нему доступ.|RAM sensors may be missing or inaccessible.
Тема оформления|Theme
Графит|Graphite
Светлая|Light
Океан|Ocean
Слива|Plum
Иней|Frost
Хвоя|Pine
Сакура|Sakura
Янтарь|Amber
Закат|Sunset
Аврора|Aurora
8-бит|8-bit
Шрифт 8-бит|8-bit font
Вид видеокарты|GPU design
Дуэт|Duo
Трио|Trio
Ореол|Halo
Режим OLED|OLED mode
Падающие снежинки|Falling snow
Снежинки · включите анимации|Snow requires animations
Анимации|Animations
Анимации отключены в системе|Animations disabled by system
Интервал обновления|Refresh interval
Единицы температуры|Temperature units
Настройки сохраняются автоматически.|Settings are saved automatically.
Настройки действуют до закрытия страницы.|Settings last until this page is closed.
Удалить Pulse с ПК|Uninstall Pulse
Приложение запросит подтверждение. Отчёты и драйвер PawnIO сохранятся.|Confirmation required. Reports and PawnIO will be kept.
Демонстрационные данные. Датчики вашего ПК не считываются.|Sample data. Your PC sensors are not being read.
Нет связи|Disconnected
Ошибка|Error
Недоступные устройства|Unavailable devices
Раздел|Section
из|of
ЦП|CPU
ГП|GPU
ОЗУ|RAM
мин|min
сек|sec
с|s
об/мин|RPM
ГБ/с|GB/s
ГБ|GB
МБ|MB
ГГц|GHz
МГц|MHz
Гц|Hz
Драйвер Ryzen Master не запущен. Проверьте установку AMD и перезагрузите ПК.|Ryzen Master driver is not running. Check the AMD installation and restart your PC.
Проверьте доступ Ryzen Master CLI к P0 или Curve Optimizer.|Check Ryzen Master CLI access to P0 or Curve Optimizer.
Нужен режим Manual для P0 или PBO с активным Curve Optimizer All Cores.|P0 requires Manual mode. PBO requires an active all-core Curve Optimizer.
Режим PBO изменился.|PBO mode changed.
Режим P0 изменился.|P0 mode changed.
Не подтверждён общий сдвиг Curve Optimizer для всех ядер.|Cannot confirm a single Curve Optimizer offset for all cores.
Изменение Curve Optimizer недоступно.|Curve Optimizer change unavailable.
Ryzen Master не найден. Запустите установщик Pulse и выберите утилиту AMD.|Ryzen Master missing. Run Pulse Setup and select the AMD utility.
Ryzen Master установлен без доступного CLI. Измените напряжение в утилите AMD. Показание Vcore доступно только для чтения.|Ryzen Master is installed without an accessible CLI. Adjust voltage in the AMD utility. Vcore is read-only.
PawnIO не подтвердил Vermeer.|PawnIO did not confirm Vermeer.
Неизвестная версия таблицы SMU|Unknown SMU table version
BIOS не подтвердил доступ к|BIOS did not confirm access to
Исходное значение|Initial value
Проверить управление|Check controls
Шаги кривой|Curve steps
Уставка P0|P0 setpoint
Смещение|Offset
все ядра|all cores
Гбит/с|Gbps
Кбит/с|Kbps
МБ/с|MB/s
бит/с|bps
Мбит/с|Mbps
Б/с|B/s
Вт|W
мВ|mV
В|V
А|A
нс|ns
л/ч|L/h
мВт·ч|mWh
дБА|dBA`.split('\n').map(line=>line.split('|')));
const phrases=new RegExp('(?<![а-яёА-ЯЁ])(?:'+[...english.keys()].sort((a,b)=>b.length-a.length)
 .map(key=>RegExp.escape?RegExp.escape(key):key.replace(/[.*+?^${}()|[\]\\]/g,'\\$&')).join('|')+')(?![а-яёА-ЯЁ])','gu');
function translated(value){
 if(language!=='en'||typeof value!=='string')return value;
 return value.replace(phrases,key=>english.get(key)).replace(/(\d),(?=\d)/g,'$1.');
}

// Keep original strings on the node, including labels refreshed by the sensors.
// Only observe text/label changes while English is active. Never rewrite HTML.
const originalText=new WeakMap();
const labels=['title','aria-label','placeholder'];
function renderLanguage(node){
 if(node.nodeType===Node.TEXT_NODE){
  if(node.parentElement?.matches('script,style'))return;
  const previous=originalText.get(node);
  const raw=previous?.shown===node.data?previous.raw:node.data;
  const shown=translated(raw);
  if(shown!==node.data)node.data=shown;
  if(shown!==raw)originalText.set(node,{raw,shown});
  else originalText.delete(node);
 }else if(node.nodeType===Node.ELEMENT_NODE&&!node.matches('script,style')){
  const originals=originalText.get(node)||{};
  for(const key of labels){
   const value=node.getAttribute(key);
   if(value==null)continue;
   const raw=originals[key]?.shown===value?originals[key].raw:value;
   const shown=translated(raw);
   if(shown!==value)node.setAttribute(key,shown);
   if(shown!==raw){originals[key]={raw,shown};originalText.set(node,originals)}
   else delete originals[key];
  }
  for(const child of node.childNodes)renderLanguage(child);
 }
}
const languageUpdates=new MutationObserver(records=>{
 for(const change of records){
  if(change.type==='childList'){
   for(const node of change.addedNodes)if(node.isConnected)renderLanguage(node);
  }else if(change.target.isConnected)renderLanguage(change.target);
 }
});
function localize(){
 languageUpdates.disconnect();
 root.lang=language;
 renderLanguage(document.body);
 renderLanguage(document.querySelector('title'));
 if(language==='en')languageUpdates.observe(document.body,{childList:true,subtree:true,characterData:true,attributeFilter:labels});
}
localize();
