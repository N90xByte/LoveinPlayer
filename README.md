
<div align="center">

<img width="100%" src="https://capsule-render.vercel.app/api?type=waving&color=0:070A12,45:111827,100:00DCA0&height=210&section=header&text=LoveinPlayer&fontSize=54&fontColor=E8FFF7&animation=fadeIn&fontAlignY=38&desc=Secure%20Media%20Player%20%7C%20LavinCrypt%20%7C%20DarkKeyAuth&descAlignY=60&descSize=15" alt="LoveinPlayer banner"/>

<h3>⚡ Secure Media Ecosystem</h3>

<p>
  پلیر ویندوزی و مجموعه ابزارهای رمزگذاری، رمزگشایی و مدیریت لایسنس ویدیو
</p>

<img src="https://img.shields.io/badge/PLATFORM-WINDOWS-0078D6?style=for-the-badge&logo=windows&logoColor=white"/>
<img src="https://img.shields.io/badge/PLAYER-.NET%20FRAMEWORK%204.8-512BD4?style=for-the-badge&logo=dotnet"/>
<img src="https://img.shields.io/badge/TOOLS-.NET%208-512BD4?style=for-the-badge&logo=dotnet"/>
<img src="https://img.shields.io/badge/AUTH-DARKKEYAUTH-00DCA0?style=for-the-badge"/>

<br/><br/>

<a href="#overview">OVERVIEW</a> •
<a href="#architecture">ARCHITECTURE</a> •
<a href="#installation">INSTALLATION</a> •
<a href="#encryption">ENCRYPTION</a> •
<a href="#security">SECURITY</a> •
<a href="#testing">TESTING</a>

<br/><br/>

<img src="https://readme-typing-svg.demolab.com?font=JetBrains+Mono&weight=600&size=16&duration=3000&pause=1000&color=00DCA0&center=true&vCenter=true&width=600&lines=Protect+Your+Media.;Encrypt.+Authenticate.+Play.;Built+for+Windows+%7C+Powered+by+C%23" alt="Typing animation"/>

</div>

---

<a id="overview"></a>

## `01 // OVERVIEW`

**LoveinPlayer** یک مجموعه نرم‌افزاری برای رمزگذاری، مدیریت و پخش فایل‌های ویدیویی محافظت‌شده است.

این پروژه از چند بخش مستقل اما هماهنگ تشکیل شده است:

| Component | Description |
|:---|:---|
| 🎬 LoveinPlayer | پلیر ویندوزی متصل به DarkKeyAuth |
| 🔐 LavinEncrypter | ابزار رمزگذاری فایل‌های ویدیویی |
| 🔓 LavinDecrypter | ابزار بازیابی فایل‌های رمزگذاری‌شده |
| ⚙️ LavinCrypt | هسته مشترک فرمت و عملیات رمزنگاری |
| ☁️ DarkKeyAuth | سرویس مدیریت لایسنس و تنظیمات |

> [!IMPORTANT]
> راهنمای اصلی اتصال به پنل، تنظیمات و Build:
>
> [`docs/00-اتصال-به-پنل-و-بیلد.md`](docs/00-اتصال-به-پنل-و-بیلد.md)
>
> این راهنما مرجع فعلی پروژه است. دستورالعمل‌های قدیمی مربوط به تنظیم دستی مقادیر سرور در سورس کلاینت منسوخ شده‌اند.

---

<a id="architecture"></a>

## `02 // PROJECT ARCHITECTURE`

```text
LoveinPlayer/
│
├── LavinCrypt/
│   └── Shared encryption engine
│
├── LavinTools/
│   ├── LavinEncrypter/
│   └── LavinDecrypter/
│
├── Lavin24Player/
│   └── Windows Media Player
│
├── tests/
│   ├── Python reference implementation
│   └── Test vectors
│
└── docs/
    ├── FORMAT.md
    └── Setup & Build Guide
```

### Technology Stack

<p align="center">
<img src="https://skillicons.dev/icons?i=cs,dotnet,python,visualstudio,windows,cloudflare,git,github" alt="Technology stack"/>
</p>

- **Language:** C#
- **Player Framework:** .NET Framework 4.8
- **Tools Framework:** .NET 8
- **UI:** Windows Forms
- **Authentication:** DarkKeyAuth
- **Testing:** Python

---

<a id="installation"></a>

## `03 // INSTALLATION & BUILD`

برای راه‌اندازی کامل پروژه، ابتدا پیش‌نیازها را نصب کنید.

### Requirements

- Windows 10 / 11
- Visual Studio 2022
- .NET Framework 4.8 Developer Pack
- .NET 8 SDK
- Python 3.x برای تست‌های مرجع
- وابستگی‌های خارجی موردنیاز پروژه

### Setup Guide

راهنمای کامل اتصال به پنل و Build:

<div align="center">

<a href="docs/00-اتصال-به-پنل-و-بیلد.md">
<img src="https://img.shields.io/badge/OPEN_SETUP_GUIDE-00DCA0?style=for-the-badge&logo=github&logoColor=black" alt="Open Setup Guide"/>
</a>

</div>

مراحل کلی:

1. دریافت سورس پروژه
2. نصب پیش‌نیازها
3. آماده‌سازی سرویس DarkKeyAuth
4. تنظیم محیط مطابق راهنمای پروژه
5. باز کردن Solution در Visual Studio
6. بررسی وابستگی‌ها و Build
7. اجرای تست‌های سازگاری

> [!WARNING]
> هیچ کلید خصوصی، Secret، توکن دسترسی، License Key واقعی یا اطلاعات محرمانه‌ای را داخل سورس عمومی قرار ندهید.

### External Dependencies

برخی وابستگی‌های پلیر ممکن است همراه مخزن توزیع نشده باشند:

- LibVLCSharp
- LibVLCSharp.WinForms
- Newtonsoft.Json
- NodaTime
- DevComponents.DotNetBar2
- BoxedAppSDK.Managed

نسخه و مسیر این وابستگی‌ها باید با فایل پروژه و راهنمای Build تطبیق داده شود.

---

<a id="encryption"></a>

## `04 // ENCRYPTION ENGINE`

هسته LavinCrypt از فرمت اختصاصی `.enc` نسخه ۲ استفاده می‌کند.

### Core Features

- رمزگذاری قطعه‌ای فایل‌ها (Chunk-Based)
- Salt مستقل برای هر فایل
- IV تصادفی
- احراز اصالت و صحت داده‌ها
- تشخیص کلید نامعتبر
- تشخیص خرابی یا دستکاری فایل
- پشتیبانی از بازیابی اطلاعات اصلی فایل

برای اطلاعات فنی بیشتر:

[`docs/FORMAT.md`](docs/FORMAT.md)

### Encryption Workflow

```mermaid
flowchart TD
    A["Original Video"] --> B["LavinEncrypter"]
    B --> C["LavinCrypt Engine"]
    C --> D["Encrypted .enc File"]
    D --> E["LoveinPlayer"]
    E --> F["License Validation"]
    F --> G["Decryption & Playback"]
```

---

<a id="security"></a>

## `05 // SECURITY & PRIVACY`

امنیت پروژه بر اساس ترکیبی از رمزگذاری فایل، اعتبارسنجی لایسنس و حفاظت از اطلاعات محلی طراحی شده است.

### Security Considerations

- ارتباط با سرویس احراز هویت باید از TLS معتبر استفاده کند.
- اطلاعات محرمانه سرور نباید در کلاینت عمومی قرار بگیرد.
- اطلاعات لایسنس محلی با استفاده از سازوکار حفاظت‌شده ویندوز نگهداری می‌شوند.
- کلیدهای رمزگذاری باید با دسترسی محدود نگهداری شوند.
- در صورت افشای کلیدها یا اطلاعات دسترسی، باید آن‌ها را تعویض کنید.

> [!IMPORTANT]
> هیچ راهکار DRM سمت کلاینت نمی‌تواند در برابر فردی که کنترل کامل سیستم و حافظه در حال اجرای برنامه را دارد، حفاظت مطلق تضمین کند.

### Privacy & Process Monitoring

نسخه فعلی ممکن است برای تشخیص برخی ابزارهای ضبط یا اشتراک‌گذاری صفحه، پردازش‌های در حال اجرا را بررسی کند و در شرایطی آن‌ها را ببندد.

این رفتار می‌تواند روی نرم‌افزارهای دیگر کاربر اثر بگذارد. پیش از انتشار عمومی، پیشنهاد می‌شود این قابلیت شفاف، قابل‌کنترل و مبتنی بر رضایت کاربر باشد.

---

<a id="testing"></a>

## `06 // TESTING`

پوشه `tests/` شامل پیاده‌سازی مرجع پایتون و داده‌های تست است.

### Install Test Dependencies

```bash
python -m pip install pytest
```

### Run Tests

```bash
python -m pytest tests
```

### Compatibility Testing

پس از Build واقعی روی ویندوز، Self-test ابزار Encrypter را مطابق راهنمای پروژه اجرا کنید.

> [!NOTE]
> موفقیت تست‌های پایتون به‌تنهایی سازگاری پیاده‌سازی C# را ثابت نمی‌کند. Build و Self-test ویندوزی نیز باید با موفقیت انجام شوند.

---

<a id="build-status"></a>

## `07 // BUILD STATUS`

> [!CAUTION]
> در زمان آماده‌سازی این نسخه از سورس، محیط توسعه دارای کامپایلر C# نبود. بنابراین کد C# در آن محیط کامپایل نشده است. منطق فرمت و رمزنگاری با پیاده‌سازی مرجع پایتون و تست‌های موجود بررسی شده، اما این بررسی جایگزین Build واقعی روی ویندوز نیست.

### Known Limitations

- سورس پلیر از کد decompile‌شده منشأ گرفته است.
- برخی وابستگی‌های خارجی همراه مخزن نیستند.
- Build نهایی باید روی ویندوز تأیید شود.
- سازگاری فرمت‌های قدیمی باید با نمونه واقعی آزمایش شود.
- امنیت DRM سمت کلاینت محدودیت ذاتی دارد.

---

<a id="contributing"></a>

## `08 // CONTRIBUTING`

از مشارکت توسعه‌دهندگان استقبال می‌شود.

برای گزارش باگ یا پیشنهاد:

1. نسخه ویندوز و .NET را ذکر کنید.
2. مراحل بازتولید مشکل را توضیح دهید.
3. پیام خطا و لاگ‌ها را بدون اطلاعات محرمانه ارسال کنید.
4. برای تغییرات فرمت، تست سازگاری اضافه کنید.
5. پیش از Pull Request، تست‌های مرتبط را اجرا کنید.

گزارش آسیب‌پذیری امنیتی را همراه جزئیات محرمانه در Issue عمومی منتشر نکنید.

---

## `09 // PROJECT NOTES`

- این پروژه برای محیط Windows طراحی شده است.
- فایل‌های جدید از فرمت `.enc` نسخه ۲ استفاده می‌کنند.
- راهنمای نصب و اتصال به پنل در پوشه `docs/` قرار دارد.
- وضعیت Build و محدودیت‌های فعلی باید پیش از انتشار هر نسخه بررسی شوند.

---

<div align="center">

<img src="https://readme-typing-svg.demolab.com?font=JetBrains+Mono&weight=600&size=18&duration=3000&pause=1000&color=00DCA0&center=true&vCenter=true&width=500&lines=LOVEINPLAYER;LAVINCRYPT;DARKKEYAUTH;SECURE+MEDIA+ECOSYSTEM" alt="Project animation"/>

<br/>

**LOVEINPLAYER · LAVINCRYPT · DARKKEYAUTH**

<sub>Built with C# · Designed for Windows · Made for Developers</sub>

<br/><br/>

<img width="100%" src="https://capsule-render.vercel.app/api?type=waving&color=0:00DCA0,50:111827,100:070A12&height=115&section=footer" alt="Footer"/>

</div>
