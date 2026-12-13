# SemBackDotNet10 — مرحلهٔ ۴۱: StrategyMapDashboardData

## تغییرات و دلیل آن‌ها

مسیر `POST /sem/api/v1/perspective/StrategyMapDashboardData` در Java و .NET با `dbo.Report_StrategyMapDashboard` در `db.sql` مقایسه شد. کنترل دسترسی سطح، کنترلر و قرارداد درخواست .NET تغییر نکردند.

- `basicDomain/Model/Entity/StrategyMapDashboard.cs`: رویه ۱۲ ستون دارد. سه ستون نگاشت‌شدهٔ شناسه و شمارش (`StrategyMapDashboardId`، `StrategyObjectCountEachPerspective` و `StrategyObjectCountKol`) از SQL `int` به `int?` خوانده می‌شوند؛ هفت خروجی `decimal(18,4)` به‌صورت `decimal?` باقی ماندند. ستون `StrategyMapDashboardPerspectId` قبلاً در JSON نبود و به آن اضافه نشد. `[Key]` حذف شد، چون مدل فقط نتیجهٔ گزارش است.
- پنج فیلد قدیمی `pcnobjectscount...` در مدل Java و قرارداد .NET هستند، اما رویهٔ موجود در `db.sql` آن‌ها را برنمی‌گرداند. `[NotMapped]` مانع درخواست این ستون‌ها توسط EF می‌شود، بدون حذف فیلدها از JSON. مقدار `null` یعنی داده در دسترس نیست، نه اینکه شمارش صفر است. اگر رویهٔ محیط مستقر نسخه‌ای متفاوت دارد، خروجی واقعی آن پیش از استقرار با این قرارداد مقایسه شود.
- `basicDomain/Repositories/StrategyMapDashboardRepository.cs` و `PerspectiveRepositories.cs`: دو پیاده‌سازی به یک repository فقط‌خواندنی در namespace مورد استفادهٔ `ServiceQueries` تبدیل شدند. پارامترها نام‌دار و پارامتری هستند و ورودی nullable با کنترل سرریز به `int?` تبدیل می‌شود. رفتار HTTP درخواست خارج از بازه در این مرحله آزموده نشده است.
- خودِ `db.sql` تغییر نکرد. یک عبارت زیرکوئری اسکالر برای `@PCNEachPerspective` در رویه، با چند ردیف منطبق بالقوه می‌تواند بیش از یک ردیف برگرداند؛ این احتمال صرفاً از روی کد SQL شناسایی شد. پیش از تغییر منطق محاسبه، روی SQL Server و با دادهٔ چند شاخص در یک ماه بررسی شود.

## راستی‌آزمایی

`Stage41Smoke` مدل و repository تولید را کامپایل می‌کند و به‌جای اجرای T-SQL با رهگیر EF Core یک `DataTableReader` نوع‌دار تحویل می‌دهد. نام و نوع هر ۱۲ ستون fixture با تعریف `db.sql` تطبیق داده شد. هر هشت بررسی مرحلهٔ ۴۱ موفق بود: پارامترهای Int32، شناسه و شمارش، نگاشت و دقت اعشار، NULL، ساختار JSON، عدم ردیابی، نتیجهٔ خالی با ورودی NULL، و رد سرریز پیش از SQL. هر هفت بررسی رگرسیون مرحلهٔ ۴۰ هم از سورس دوباره اجرا و موفق شد. پس از استخراج بسته، از پوشهٔ اصلی اجرا کنید:

```bash
dotnet run --project Stage41Smoke/Smoke.csproj
dotnet run --project Stage40Smoke/Smoke.csproj
```

Restore پروژهٔ کامل با ترکیب منابع محلی `work/feed` و `/usr/share/dotnet-packages` همچنان ناموفق است (`NU1101` و `NU1102`؛ از جمله `Microsoft.Data.SqlClient`، `DocumentFormat.OpenXml` و نسخهٔ موردنیاز `Microsoft.IdentityModel.Tokens`). بنابراین Build کامل، اجرای رویه روی SQL Server و درخواست HTTP با مجوز واقعی تأیید نشده‌اند.

## معیار تأیید روی محیط آزمون

پس از Restore و Build کامل، هر دو endpoint نقشهٔ استراتژی با کاربر عضو سطح و کاربر فاقد دسترسی آزمایش شوند. برای `StrategyMapData` دادهٔ ریشه و فرزند، و برای داشبورد حالت نتیجهٔ خالی، یک منظر با امتیاز `NULL`، و چند شاخص با مقدار برنامه در همان ماه بررسی شود. قرارداد JSON روی فرانت‌اند نیز با خروجی واقعی مقایسه شود. مسیرهای LDAP، DI و ثبت مقادیر روزانه در این مرحله تغییر نکردند.
