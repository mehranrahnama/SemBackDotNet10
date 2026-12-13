# مرحلهٔ ۵۷ — جدا کردن گردش‌کار ناقص Measure از میزبان

## تغییرات

- در `Program.cs` ثبت‌های `IMeasureService → MeasureServiceImpl`، `IMeasureCatalogService → MeasureCatalogServiceImpl` و کلاینت تایپ‌شدهٔ `HamsooMeasureService` حذف شدند. پیاده‌سازی‌ها از سورس حذف نشدند. این کار رفع وابستگی با پیاده‌سازی مخزن نیست: گردش‌کار ناقص عمداً از گراف DI کنار گذاشته شد. اعتبارسنجی سخت‌گیرانه و ثبت سرویس‌های محدود دیگری که قبلاً وصل بودند تغییر نکردند.
- در `measureDomain/controller/MeasureCatalogController.cs` مسیر `GET /api/v1/measureCatalog/insertHamsooMeasure` و `[CheckAccess]` حفظ شدند. پس از عبور از سیاست دسترسی، پاسخ `501` با `{"error":"HAMSOO_MEASURE_IMPORT_DISABLED"}` بازمی‌گردد؛ کنترلر کلاینت همسو را صدا نمی‌زند و هیچ داده‌ای نمی‌نویسد. این پاسخ عمداً جایگزین اجرای importer شده و معادل نتیجهٔ موفق Java نیست.

## مقایسه با Java و SQL

در Java، تغییر مدیر یا تسهیلگر Measure با انتخاب رکوردهای حذف‌نشده در دورهٔ موردنظر، ثبت لاگ و به‌روزرسانی Measure و Catalog همراه است؛ مسیر مستقل Catalog همان فیلتر دوره را ندارد. وجود ستون‌های `Modir` و `Tashilgar` در `dbo.tblDimMeasure` و `dbo.tblDimMeasureCatalog` در `db.sql` برای اثبات معادل‌بودن رفتار یا صحت tenant و تراکنش کافی نیست. importer همسو نیز می‌تواند پیش از شکست گام‌های بعدی به ذخیرهٔ واحد برسد؛ اتصال دوباره مستلزم بازبینی ترتیب عملیات و اتمی‌بودن آن است. هیچ SQL اجرا، و هیچ مسیر نوشتن جدیدی فعال نشد.

## شواهد اجرا

- Restore کامل موفق. با `NuGetAudit=false` انجام شد و ممیزی امنیتی نیست. Build کامل با SDK `10.0.403`: ۰ خطا و ۵۶۶ هشدار.
- probe میزبان Development با اعتبارسنجی سخت‌گیرانه پیش از گوش‌دادن با خروجی `134` شکست خورد. دو نوع حل‌نشدهٔ گزارش‌شده: `IUserService` برای `UserRoleServiceImpl` و `IRemainingServiceQueries` برای `UserServiceImpl`. دو خطای مخزن Measure مرحلهٔ قبل دیگر در probe دیده نشدند. این به‌معنی سالم‌بودن کل گراف پس از رفع دو مانع نیست.
- آزمون HTTP ایزوله با کنترلر واقعی و سیاست آزمایشی: ناشناس `401`، کاربر فاقد مجوز `403`، کاربر مجاز `501` و کد `HAMSOO_MEASURE_IMPORT_DISABLED`. اجرا با مسیر مطلق DLL موفق بود. خروجی Restore پروژهٔ آزمون هشدار `NU1603` داشت (حل وابستگی Newtonsoft.Json در نسخهٔ `13.0.3` به‌جای `13.0.1`).
- مقایسهٔ سورس با آرشیو مرحلهٔ ۵۶ تأیید کرد تنها فایل‌های اجرایی عوض‌شده `Program.cs` و کنترلر همسو هستند. گزارش و پروژهٔ آزمون جداگانه افزوده شدند.

### بازتولید آزمون ایزوله

از ریشهٔ آرشیو استخراج‌شده، با SDK .NET 10 و فید NuGet قابل دسترس اجرا کنید:

```bash
dotnet build Stage57MeasureBoundary/MeasureBoundary.csproj
dotnet "$(realpath Stage57MeasureBoundary/bin/Debug/net10.0/MeasureBoundary.dll)"
```

آزمون از ASP.NET Core و `[CheckAccess]` واقعی استفاده می‌کند ولی برای همان نام سیاست، احراز هویت و تصمیم‌گیری دسترسیِ ساختگی دارد؛ میزبان برنامه، JWT/LDAP، سیاست واقعی دسترسی، SQL Server، tenant، rollback و استقرار را اعتبارسنجی نمی‌کند. لاگ‌ها در `SemBackDotNet10/migration/verification/` هستند.

## ادامهٔ مهاجرت

ابتدا کاربردهای واقعی `IUserService` در `UserRoleServiceImpl` و قرارداد `IRemainingServiceQueries` در `UserServiceImpl` با Java تطبیق داده شوند؛ سپس probe سخت‌گیرانه بدون ثبت صوری دوباره اجرا شود. پذیرش SQL فقط پس از بازبینی DBA و روی دیتابیس خالی و یک‌بارمصرفِ صریحاً تعیین‌شده انجام شود. Stage42 همچنان اعمال نشده و writerها تا اثبات مجوز، tenant، رفتار Java و rollback نباید فعال شوند.
