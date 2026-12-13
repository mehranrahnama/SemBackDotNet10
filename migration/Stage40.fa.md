# SemBackDotNet10 — مرحلهٔ ۴۰: گزارش StrategyMapData

## تغییرات و دلیل آن‌ها

- `POST /sem/api/v1/perspective/StrategyMapData` از مسیر `PerspectiveServiceImpl` → `ServiceQueries` → `StrategyMapRepository` به `dbo.Report_StrategyMap` می‌رسد. عملیات خواندن و کنترل دسترسی سطح در سرویس، مانند پیاده‌سازی Java، حفظ شدند.
- در `/mnt/data/db.sql`، شناسه‌های خروجیِ رویه از ستون‌های SQL Server از نوع `int` می‌آیند. `ParentId` برای ریشه می‌تواند `NULL` باشد و امتیاز `strategyObjectPCN` خروجی اعشاری است و می‌تواند `NULL` باشد. نوع‌های `int?` و `decimal?` که در نسخهٔ قبلی اعمال شده بودند حفظ شدند. صفت `[Key]` برداشته شد تا مدل نتیجه، مدل جدول یا موجودیت قابل‌ردیابی نباشد. نام فیلدهای JSON تغییر نکرد.
- دو مسیر جداگانهٔ اجرای گزارش به یک repository فقط‌خواندنی در `basicDomain/Repositories/StrategyMapRepository.cs` تبدیل شدند. فقط همان پیاده‌سازی که `ServiceQueries` استفاده می‌کند باقی مانده است. رویه با پارامترهای نام‌دار فراخوانی می‌شود. ورودی‌های `long?` سرویس پیش از ارسال، با بررسی سرریز به `int?` تبدیل می‌شوند؛ `NULL` حفظ می‌شود. رفتار HTTP برای مقادیر خارج از بازه تغییر داده یا آزموده نشده است.
- ردپشتهٔ گزارش‌شدهٔ `InvalidCastException` نشان می‌داد نسخهٔ مستقر سعی داشته SQL `int` را با `GetInt64` بخواند. آزمون این مرحله خواندن `Int32` و دادهٔ `NULL` را تأیید می‌کند؛ علت قطعی `SqlNullValueException` در محیط مستقر هنوز مشخص نیست.

## راستی‌آزمایی

`Stage40Smoke` خودِ مدل و repository پروژه را کامپایل می‌کند. رهگیر EF Core با ارائه‌دهندهٔ SQLite، اجرای فرمان را با `DataTableReader` دارای ستون‌های نوع‌دار جایگزین می‌کند. هفت بررسی موفق: پارامترهای `Int32`، خواندن شناسه‌ها و NULLهای ریشه، خواندن ردیف فرزند و حفظ دقت اعشار، عدم ردیابی، حفظ قرارداد JSON تحت تنظیمات وب، ارسال `NULL` برای ماه و نتیجهٔ خالی، و رد سرریز پیش از اجرای SQL. Build آزمون: صفر خطا و صفر هشدار. پس از استخراج: `dotnet run --project Stage40Smoke/Smoke.csproj`.

Restore حل‌نامهٔ اصلی با منبع محلی به دلیل `NU1101` (از جمله `ClosedXML`، `Microsoft.EntityFrameworkCore.SqlServer` و `MiNET`) انجام نشد. این آزمون اجرای رویه، Build کامل، HTTP واقعی، SQL Server یا مجوزهای محیط مستقر را تأیید نمی‌کند.

## کار باقی‌مانده

پس از در دسترس شدن NuGet، Restore/Build کامل و درخواست واقعی روی SQL Server با یک منظر ریشهٔ دارای `ParentId = NULL` و یک منظر فرزند آزموده شود. گزارش `StrategyMapDashboardData` و موارد باز `IUserService`، LDAP و نوشتن مقادیر روزانه در این مرحله تغییر نکردند.
