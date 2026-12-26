<div align="center">

# 🌀 AEROFLOW — Thermal & Fan Control

**Стильная утилита мониторинга охлаждения и прямого управления вентиляторами для ноутбуков GIGABYTE AORUS на Windows 11.**

![Platform](https://img.shields.io/badge/Windows%2011-C%23%20%2F%20.NET%2010-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![Hardware](https://img.shields.io/badge/Hardware-WMI%20ACPI%20%2B%20NVIDIA-76B900?style=for-the-badge&logo=nvidia&logoColor=white)
![UI](https://img.shields.io/badge/UI-WebView2%20Instrument-00A4EF?style=for-the-badge)

[**⬇️ Скачать Aeroflow.exe (Releases)**](https://github.com/inderdrag/Aeroflow/releases)

</div>

---

## ✨ О проекте

**AEROFLOW** — лёгкая, быстрая и визуально выверенная альтернатива громоздким фирменным центрам управления охлаждением. Разработана специально для ноутбуков **GIGABYTE AORUS** (в т.ч. AORUS 17 XE4) и сочетает низкоуровневое управление оборудованием на C# с современным приборным интерфейсом на WebView2.

## 🚀 Ключевые возможности

- 🌀 **Прямое управление кулерами (`GigabyteWmiController.cs`)** — работа напрямую через Windows WMI ACPI (`root\WMI` → `GB_WMIACPI_Get` / `GB_WMIACPI_Set`) без сторонних драйверов.
- 🌡️ **Телеметрия в реальном времени (`SystemMetricsReader.cs`)** — температура и нагрузка CPU/GPU (`nvidia-smi`), потребление ОЗУ и обороты крыльчаток.
- 🎨 **Тёмный приборный UI** — кастомная тёмная рамка окна Windows 11 (`DWMWA_USE_IMMERSIVE_DARK_MODE`), моноширинная типографика JetBrains Mono и анимированный индикатор вентилятора.
- 🛡️ **Защита от дублирования** — глобальный мьютекс (`Global\AeroflowFanControlMutex`) гарантирует запуск только одного экземпляра утилиты.

## 📥 Скачать и запустить

1. Скачайте **`Aeroflow.exe`** из раздела [**Releases**](https://github.com/inderdrag/Aeroflow/releases).
2. Запустите файл (приложение автоматически запросит права администратора UAC для доступа к WMI ACPI).

> [!IMPORTANT]
> Для управления оборотами вентиляторов требуются права администратора и совместимый ноутбук GIGABYTE / AORUS с интерфейсом `GB_WMIACPI`.

## 📂 Структура проекта

```text
├── Hardware/
│   ├── GigabyteWmiController.cs   # Управление вентиляторами через WMI ACPI
│   ├── FanService.cs              # Логика режимов и кривых охлаждения
│   └── SystemMetricsReader.cs     # CPU, RAM и NVIDIA GPU (nvidia-smi)
├── wwwroot/                       # Приборный WebView2-интерфейс
├── MainForm.cs & Program.cs       # Нативное окно Windows и точка входа
└── Aeroflow.csproj
```