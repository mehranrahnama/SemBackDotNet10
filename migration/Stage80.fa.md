# مرحلهٔ ۸۰ — بازاجرای آزمون آفلاین EF Core SQL Server برای GET تکی

بستهٔ مبنا `SemBackDotNet10-Stage79.zip` (با SHA-256 تأییدشده) و مبنای کد برنامه همچنان مرحلهٔ ۷۶ است. مسیر بررسی `GET /api/v1/stakeholderneedsPriority?id=…` است. کد، نگاشت EF، DI، SQL و مسیرهای نوشتن دست‌نخورده‌اند؛ این مرحله شواهد تازهٔ اجرای آزمون ثبت می‌کند. خروجی کاتالوگ واقعی یا تأیید DBA دریافت نشد و `db.sql` فقط به‌عنوان متن مرجع خوانده شد.

## نتیجهٔ اجرا

- Restore آزمون `Stage75NeedPrioritySql` با منبع اصلی با خطاهای HTTP 429 و پایان مهلت مواجه شد. Restore با منبع عمومی `dotnet-public` و سپس با یک منبع محلی از بسته‌های عمومی موفق شد. بسته‌ها یا cache در ZIP نیستند. نسخه‌های حل‌شده در `verification/Stage80.Provider.Packages.txt` ثبت شدند؛ نسخه‌های ارجاع‌شده در پروژه تغییر نکردند. `NuGetAudit=false` فقط آرگومان تشخیصی Restore بود، نه تغییر پروژه یا بررسی امنیتی وابستگی‌ها.
- Build آزمون با SDK `10.0.403` بدون خطا و هشدار کامل شد. هر ۷ بررسی آزمون گذشت؛ متن فرمان و پارامتر ثبت‌شده عیناً با لاگ تاریخی ۷۵ برابر بودند. آزمون از repository و تنظیمات نگاشت پروژه با DbContext کوچکِ آزمایشی استفاده کرد؛ interceptor بازشدن اتصال را متوقف و فرمان را قبل از اجرا ثبت کرد. این نتیجه هیچ اجرای SQL یا تبدیل دادهٔ واقعی را ثابت نمی‌کند.
- EF یک SELECT با `TOP(2)`، شش فیلد پاسخ، یک `LEFT JOIN` و پارامتر `Int32` ساخت؛ ستون‌های ممیزی جزو SELECT نبودند. بررسی ایستای مرحلهٔ ۷۶ با **لاگ تازه** اجرا شد و هر ۱۰ بررسی موفق بود. اختلاف حروف جدول اولویت و پنج ستون آن، و اختلاف طول دو فیلد عنوان (`nvarchar(max)` در نگاشت در برابر `nvarchar(500)` و `nvarchar(200)` در dump)، دوباره مشاهده شد. هیچ‌یک بدون شواهد مقصد دلیل تغییر نگاشت نیست.
- Restore پروژهٔ کامل با NuGet اصلی در پراکسی با ۴۲۹ و `NU1301` شکست خورد. کوشش دو‌منبعی نیز با ۴۲۹ و قطع جریان دانلود برای بعضی بسته‌های Roslyn به مهلت ۶۵ ثانیه رسید (`exit=124`). Build کامل انجام نشد. لاگ‌ها: `verification/Stage80.Full.Restore.log` و `verification/Stage80.Full.AlternateRestore.log`.

## بازتولید

از ریشهٔ ZIP استخراج‌شده، با SDK ‎.NET 10 و Python 3؛ `db.sql` را جداگانه بدهید و اجرا یا import نکنید. منبع دلخواهِ مصوب، باید نسخه‌های لازم را داشته باشد. نمونهٔ زیر از منبع عمومی‌ای استفاده می‌کند که در این مرحله پاسخ داد:

```bash
P=Stage75NeedPrioritySql/NeedPrioritySql.csproj
V=SemBackDotNet10/migration/verification
DDL=/path/to/db.sql
set -o pipefail
dotnet restore "$P" --source https://pkgs.dev.azure.com/dnceng/public/_packaging/dotnet-public/nuget/v3/index.json --disable-parallel -p:NuGetAudit=false
dotnet build "$P" --no-restore
dotnet run --project "$P" --no-build -- "$DDL" | tee provider-run.log
python3 "$V/check-stage76-catalog-inputs.py" "$DDL" provider-run.log
```

## شرط ادامه در محیط آزمایشی

خروجی پالایش‌شدهٔ probeهای ۷۶ و ۷۹ را با collation واقعی و تأیید رؤیت متادیتا از DBA بگیرید. `NULL` بدون این تأیید نتیجهٔ قطعی نیست؛ دسترسی مؤثر SELECT حساب برنامه نیز جداگانه بررسی شود. پس از حل نام‌ها و تأیید fixture، پیش‌پرواز ۷۲ و GET میزبان واقعی را اجرا کنید. این مرحله پیش‌پرواز، SQL Server مقصد، احراز هویت، جداسازی مستأجر، LDAP/Keycloak یا استقرار را تأیید نمی‌کند. SQL مرحلهٔ ۴۲ اجرا نشد.
