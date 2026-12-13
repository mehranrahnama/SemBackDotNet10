# مرحلهٔ ۴۳ — جداسازی خواندن کاربران و نقش‌ها

## تغییرات و دلیل آن‌ها

- `basicDomain/service/UserDirectory.cs`: قرارداد کوچک `IUserDirectory` برای یافتن کاربر، بررسی نقش و صفحه‌بندی اضافه شد و در `Program.cs` به‌صورت Scoped ثبت شد. مصرف‌کننده‌های همگام از کوئری همگام EF استفاده می‌کنند؛ انتظار همگام روی Task وارد مسیر نشده است.
- جداسازی tenant: اگر tenant تعیین نشده باشد، کوئری اجرا نمی‌شود. کاربرِ tenant دیگر حتی با داشتن ردیف عضویت پذیرفته نمی‌شود. کاربر قدیمی با `TenantId = NULL` فقط برای جست‌وجوی دارای سطح مشخص و با عضویت در همان سطحِ tenant جاری دیده می‌شود؛ بنابراین در دو فهرست بدون `levelId` نمایش داده نمی‌شود. این محدودیت در استقرار آزمایشی باید با داده‌های قدیمی بررسی شود.
- `basicDomain/controller/UserController.cs`: مسیرهای `POST /api/v1/user/tashilgar` و `POST /api/v1/user/modir` دیگر برای لیست‌کردن به `UserServiceImpl` و آداپتورهای آن متکی نیستند. نقش‌ها و انتخاب شناسه، نام و نام خانوادگی از کوئری Java تطبیق داده شدند. بدنهٔ `{ "filter": "..." }` و رشتهٔ JSON پشتیبانی می‌شود. ترتیب بر اساس `id`/`userId`، `nameF`، `familyF` و `userName` کنترل می‌شود؛ صفحه‌بندی در مقادیر برابر با شناسه پایدار می‌ماند و عضویت تکراری در نقش کاربر را تکرار نمی‌کند.
- `actionDomain/service/impl/ActionActPlanServiceImpl*.cs`: بررسی نقش‌های `Administrators` و `Modiriat` در گزارش پیشرفت به directory منتقل شد. در ویرایش اقدام اصلاحی، پیش از تعیین مجری، تعلق سطح به tenant و دسترسی سطح بررسی می‌شود. `actionDomain/repository/ActionActPlanRepository.Corrections.cs` سطح را همراه رکورد بارگیری می‌کند. مجری به‌صورت entity ردیابی‌شده از همان واحد کار برمی‌گردد.
- مرجع طرح داده: `db.sql`، جداول `tblUser`، `tblUserRoles`، `tblRoles`، `tblPlaningLevelUser` و `tblPlaningLevel`. هیچ SQL یا Java مرجع تغییر نکرد؛ وصلهٔ SQL مرحلهٔ ۴۲ به قوت خود باقی است و اعمال نشده است.

## نتایج بررسی

`Stage43Smoke` با .NET SDK ‎10.0.403 کامپایل شد و هر ۱۰ بررسی روی SQLite درون‌حافظه‌ای موفق بود. آزمون از سورس واقعی directory، controller، DTO و tenant context استفاده می‌کند، اما مدل EF و وابستگی‌های دیگر به محیط آزمون محدودند. این آزمون فراخوانی مستقیم کنترلر است، نه HTTP؛ زنجیرهٔ MVC، `CheckAccess`، DI کامل پروژه، `ActionActPlanServiceImpl` و رفتار SQL Server یا LDAP را در زمان اجرا تأیید نمی‌کند. جایگزین‌های آزمون فقط در `Stage43Smoke` هستند و در کد اصلی آداپتور صوری ثبت نشده است.

برای بازاجرا از ریشهٔ ZIP استخراج‌شده، با دسترسی به NuGet:

```sh
dotnet run --project Stage43Smoke/Smoke.csproj
```

Restore پروژهٔ کامل با feed محلی در `NU1101` متوقف شد؛ از جمله `Microsoft.Data.SqlClient`، `DocumentFormat.OpenXml` و `Elastic.Clients.Elasticsearch` در آن feed در دسترس نبودند. در نتیجه Build کامل، راه‌اندازی برنامه و رفتار مسیرهای تغییرکرده در محیط استقرار تأیید نشده‌اند.

## کارهای باز

- Restore از feed کامل و Build؛ سپس بررسی DI واقعی و اجرای هر دو مسیر نقش و مسیر اصلاح اقدام روی SQL Server با حساب‌های مجاز و غیرمجاز، از جمله کاربران قدیمی.
- مصرف‌کننده‌های دیگر `IUserService` همچنان در امنیت، اقدام و شاخص وجود دارند. قراردادهای `IRemainingServiceQueries` و `IRemainingExternalServices` حل نشده‌اند؛ مسیرهای دیگر `UserController` همچنان به وابستگی‌های قبلی متکی‌اند.
- پیوست‌ها، مقادیر روزانه/انحراف، قرارداد `measureCatalog`، خطای React و اجرای وصلهٔ مرحلهٔ ۴۲ روی SQL Server در این مرحله بسته نشدند.
