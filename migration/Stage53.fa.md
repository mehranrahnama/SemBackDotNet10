# مرحلهٔ ۵۳ — Build کامل و بررسی DI سخت‌گیرانه

## اجرای تأییدشده

- SDK: `10.0.403`. بسته‌های مفقود به منابع محلی موقت اضافه شدند، بدون تغییر نسخه، `NuGet.Config` یا فایل پروژه. برای دو بستهٔ بزرگ، بازه و اندازهٔ هر قطعه و سلامت ZIP نهایی بررسی شد. Restore کامل میزبان با منابع محلی و `NuGetAudit=false` موفق شد؛ این نتیجه ممیزی امنیتی بسته‌ها نیست.
- `dotnet build work/net/SemBackDotNet10.csproj --no-restore --nologo --disable-build-servers`: موفق، ۰ خطا و ۵۶۸ هشدار.
- اجرای مجدد `Stage52RoleReader`: هر ۸ بررسی موفق؛ با مخزن آزمایشی، نه DB.
- `bash work/net/migration/verify-stage51-host.sh work/net/bin/Debug/net10.0/SemBackDotNet10.dll`: ناموفق با خروج ۱۳۴. محیط Development ایزوله، اعتبارسنجی فعال، اعمال migration در startup خاموش، مقصد DB غیرعملیاتی و بدون تنظیمات/اعتبارنامهٔ واقعی. میزبان روی پورت گوش نداد. آزمون HTTP انجام نشد.

## وابستگی‌های گزارش‌شده

اعتبارسنجی ۶ descriptor را ناموفق اعلام کرد؛ در مجموع ۵ نوع مفقود گزارش شد. فهرست فقط اولین مانع مشاهده‌شده در هر زنجیره است و جامع بودن گراف را ثابت نمی‌کند.

| نوع مفقود | مصرف‌کنندهٔ مشاهده‌شده | نتیجهٔ بررسی منبع |
| --- | --- | --- |
| `IActionPlanCatalogService` | `ActionPlanServiceImpl`؛ به‌صورت انتقالی `WebServicesServiceImpl` | پیاده‌سازی کاتالوگ موجود است، اما خودش `IActionPlanService` می‌خواهد؛ ثبت مستقیم چرخه ایجاد می‌کند. در `ActionPlanServiceImpl` دات‌نت، فیلد فعلاً فقط مقداردهی می‌شود، ولی Java از سرویس کاتالوگ در مسیرهای واقعی خواندن و نوشتن استفاده می‌کند و وابستگی را `@Lazy` می‌گیرد. ابتدا باید مسیرهای موجود و ناتمام با دقت تفکیک شوند. |
| `MeasureRepository` | `MeasureServiceImpl` | قرارداد مخزن است، نه موجودیت هم‌نام. پیاده‌سازی منطبق برای ثبت پیدا نشد؛ مسیرهای واقعی `SaveAsync`، `SaveAllAsync` و `existsByMeasureCatalogId` دارد. |
| `MeasureCatalogRepository` | `MeasureCatalogServiceImpl` | فقط قرارداد پیدا شد؛ مصرف فعلی شامل فیلتر `Deleted`، خواندن و `SaveAllAsync` است. مخزن عمومی بدون بررسی رفتار Java جایگزین نشده است. |
| `IUserService` | `UserRoleServiceImpl` | `UserServiceImpl` فعلی به‌عنوان کلاس مستقل ثبت شده و `IUserService` را پیاده نمی‌کند. تغییر نقش هم lookup واقعی کاربر و هم `DeactivateUser` می‌خواهد؛ `IUserRoleReader` جایگزین این دو عملیات نیست. |
| `IRemainingServiceQueries` | `SemBackDotNet10.service.impl.UserServiceImpl` | قرارداد خواندن چنددامنه‌ای است. `IRemainingExternalServices` نیز در سازنده لازم است، اما در این اجرا به‌عنوان خطای مشاهده‌شده گزارش نشد؛ الزامات ابطال نشست و تراکنش مانع آداپتور صوری هستند. |

## مرز مرحله و گام بعدی

کد اجرایی و ثبت‌های DI در این مرحله تغییر نکردند. گام پیشنهادی: ابتدا مسیر کاتالوگ را در گراف Action از وابستگی تزریقیِ فعلاً بلااستفاده جدا و رفتار عملیات متناظر Java را بررسی کنید؛ سپس probe را بدون تغییر معیار اجرا کنید. برای Measure و حساب کاربر، آداپتورهای واقعی به‌همراه آزمون دامنه و تراکنش لازم‌اند. موفقیت Build جایگزین تأیید راه‌اندازی، HTTP، مجوز تولید یا SQL Server نیست. Stage42 اعمال نشد و هیچ مسیر نوشتنی فعال نشد. پذیرش Stage50 همچنان فقط روی DB خالی، موقت و صراحتاً تعیین‌شده مجاز است.

شواهد پیوست: `migration/verification/Stage53.*.log`.
