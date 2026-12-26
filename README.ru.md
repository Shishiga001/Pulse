<div align="center">

  <img src="docs/brand/pulse-banner.png" alt="Pulse — focus on the game" width="100%">

  <h1>Pulse</h1>
  <p><strong>Управление игровыми сеансами и мониторинг производительности Windows.</strong></p>

  <a href="https://github.com/Shishiga001/Pulse/releases"><img alt="Скачать Pulse" src="https://img.shields.io/badge/DOWNLOAD-PULSE-BCFA67?style=for-the-badge&logo=github&logoColor=101312"></a>
  <a href="https://github.com/Shishiga001/Pulse/releases"><img alt="Стабильная версия" src="https://img.shields.io/badge/STATUS-STABLE-334155?style=for-the-badge"></a>

  <p>
    <img alt="Windows x64" src="https://img.shields.io/badge/Windows-x64-2675BF?style=flat-square&logo=windows&logoColor=white">
    <img alt="C# / WPF" src="https://img.shields.io/badge/C%23-WPF-6842B9?style=flat-square">
    <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square">
    <a href="LICENSE"><img alt="Лицензия GPL-3.0" src="https://img.shields.io/badge/License-GPL--3.0-BCFA67?style=flat-square"></a>
    <img alt="Портативная версия" src="https://img.shields.io/badge/Distribution-portable-30363D?style=flat-square">
  </p>

  <p>
    <a href="#о-программе">О программе</a> ·
    <a href="#возможности">Возможности</a> ·
    <a href="#скриншоты">Скриншоты</a> ·
    <a href="#скачивание">Скачать</a> ·
    <a href="#сборка">Сборка</a> ·
    <a href="README.md">English</a>
  </p>
</div>

---

## О программе

Pulse — портативная утилита для оптимизации FPS в играх на Windows. Она уменьшает нагрузку от выбранных фоновых приложений, освобождает ресурсы для игры и восстанавливает поддерживаемые настройки после сеанса.

<div align="center">
  <img src="docs/screenshots/pulse.png" alt="Главное окно Pulse с показателями нагрузки и игровыми режимами" width="860">
  <br>
  <sub>Pulse 2.0.0 · Главная панель и параметры стандартного режима</sub>
</div>

> [!NOTE]
> Чтобы оценить эффект оптимизации, сравни средний FPS и 1% low до и после в одной и той же игровой сцене.

## Возможности

| Функция | Что она делает |
| :--- | :--- |
| **Умный фон** | Измеряет активность процессов и выборочно ограничивает разрешённые приложения при устойчивой нагрузке. |
| **Мониторинг ПК** | Показывает загрузку процессора, видеокарты, оперативной памяти и VRAM. |
| **Профили игр** | Хранит настройки и исключения для каждой выбранной игры. |
| **Управление процессором** | Приоритет процессов, EcoQoS и CPU Sets при наличии поддержки. |
| **Диагностика FPS** | Сравнение времени кадра и процессорных режимов с совместимым PresentMon. |
| **Просадки FPS** | Находит длинные кадры и показывает, что происходило с процессором, видеокартой и памятью в тот же момент. |
| **Управление сеансами** | Локальные отчёты, журнал изменений и возврат поддерживаемых настроек. |

### Три режима работы

| Режим | Назначение |
| :--- | :--- |
| **Стандартный** | Выбранные обратимые настройки игрового сеанса. |
| **Умный фон** | Адаптивное снижение приоритета разрешённых фоновых процессов. |
| **Максимальный** | Более активное управление выбранными приложениями и оверлеями. Перед запуском сохрани работу. |

### Анализ времени кадра

В «FPS и ядра» сделай минутный замер А или Б и нажми **«Просадки»**. Выбери пик на графике и посмотри время кадра, активность GPU и нагрузку вне игры. При импорте CSV используются только данные записи. Совпадение по времени само по себе не доказывает причину.

<div align="center">
  <a href="docs/screenshots/drops.png"><img src="docs/screenshots/drops.png" alt="Разбор задержки кадра в Pulse на тестовых данных" width="860"></a>
  <br>
  <sub>Разбор просадки FPS на тестовых данных.</sub>
</div>

## Скриншоты

<div align="center">

| Умный фон | Автоподбор FPS |
| :---: | :---: |
| <a href="docs/screenshots/smart.png"><img src="docs/screenshots/smart.png" alt="Мониторинг процессов" width="420"></a> | <a href="docs/screenshots/auto.png"><img src="docs/screenshots/auto.png" alt="Автоподбор режима FPS" width="420"></a> |
| **Фоновые процессы** | **FPS и ядра** |
| <a href="docs/screenshots/components.png"><img src="docs/screenshots/components.png" alt="Выбор фоновых приложений и оверлеев" width="420"></a> | <a href="docs/screenshots/fps.png"><img src="docs/screenshots/fps.png" alt="Сравнение времени кадра и настройки ядер" width="420"></a> |

</div>

Нажми на любой скриншот, чтобы открыть его в полном размере.

## Скачивание

| Файл | Платформа | Ссылка |
| :--- | :--- | :--- |
| Портативный `Pulse.exe` | Windows x64 | [**Скачать из Releases**](https://github.com/Shishiga001/Pulse/releases) |
| История версий | Windows x64 | [Все релизы](https://github.com/Shishiga001/Pulse/releases) |

### Как пользоваться

1. Открой последний опубликованный релиз и скачай `Pulse.exe` из **Assets**. Если доступен `SHA256SUMS.txt`, сравни указанную сумму с результатом `Get-FileHash .\Pulse.exe -Algorithm SHA256`.
2. Запусти Pulse и выбери игру.
3. Проверь список фоновых приложений, выбери режим и подтверди действия.
4. По окончании игры заверши сеанс и дождись восстановления настроек.

**Требования:** Windows x64, .NET Framework 4.8. Совместимый PresentMon нужен только для расширенных замеров времени кадра.

> [!WARNING]
> Файл Pulse.exe не имеет цифровой подписи. Максимальный режим может закрывать выбранные приложения, поэтому заранее сохрани документы и проверь список процессов.

## Сборка

Проект написан на C# и WPF. Для компиляции нужны Windows x64, .NET Framework 4.8 и PowerShell 7. Зависимости NuGet не требуются.

```powershell
.\build.ps1
```

Готовый файл появится в `dist/Pulse.exe`.

### Как оценить результат

В разделе «FPS и ядра» можно сравнить два замера одной игровой сцены: сначала без Pulse, затем с выбранным игровым режимом. Используй одинаковое разрешение и настройки графики. Сравни FPS и время кадра, чтобы определить наиболее подходящую конфигурацию для своего ПК.

Безопасная проверка — `.\scripts\Verify.ps1`. Она проверяет сборку и расчёты на тестовых данных. Расширенные тесты `.\tests\run.ps1` запускают процессы и работают с окнами. Их запускают отдельно с явного разрешения.

## Документация

- [English README](README.md)
- [Подробная инструкция](docs/Guide.ru.txt)
- [История изменений](CHANGELOG.md)
- [Все релизы](https://github.com/Shishiga001/Pulse/releases)

## Лицензия

Copyright © 2026 Shishiga001. Текущий исходный код распространяется по [лицензии GNU GPL версии 3](LICENSE) (GPL-3.0-only). Ранее опубликованные релизы вплоть до v2.0.0 сохраняют исходную лицензию MIT. Внешние инструменты, например PresentMon, не входят в комплект и сохраняют собственные лицензии.

## Обратная связь

Если нашёл ошибку или хочешь предложить улучшение, создай [Issue](https://github.com/Shishiga001/Pulse/issues). Укажи версию Pulse и Windows, шаги воспроизведения и ожидаемое поведение. Не публикуй личные данные, пароли и конфиденциальные журналы.

---

<div align="center">

  <strong>PULSE</strong><br>
  <sub>Мониторинг · Управление · Восстановление</sub><br><br>
  <a href="https://github.com/Shishiga001/Pulse">Репозиторий</a> ·
  <a href="https://github.com/Shishiga001/Pulse/releases">Релизы</a> ·
  <a href="https://github.com/Shishiga001/Pulse/issues">Issues</a>

  <sub>Если Pulse оказался полезным, можешь поставить звезду репозиторию.</sub>
</div>
