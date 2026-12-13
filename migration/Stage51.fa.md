# مرحلهٔ ۵۱ — Build کامل میزبان و بررسی راه‌اندازی سخت‌گیرانه

## نتیجه

- Restore پروژهٔ کامل `SemBackDotNet10.csproj` با منابع محلی و بسته‌های رسمی دریافت‌شده موفق شد (`exit=0`). هیچ نسخه یا مرجع بسته‌ای در پروژه تغییر نکرد. این Restore با `NuGetAudit=false` اجرا شد و بررسی آسیب‌پذیری وابستگی‌ها نیست.
- Build کامل Debug با SDK `10.0.403` و `--no-restore --disable-build-servers` موفق شد: **۰ خطا، ۵۶۸ هشدار**. فراوان‌ترین هشدارها `CS0105` (۲۲۱ تکرار import)، `CS8602` (۱۰۴ دسترسی با احتمال null)، `CS8714` (۸۹ محدودیت null در نوع عمومی) و `CS8618` (۷۷ عضو non-null مقداردهی‌نشده) بودند. موفقیت Build به معنای موفقیت راه‌اندازی نیست.
- راه‌اندازی واقعی DLL در حالت Development با اعتبارسنجی سخت‌گیرانهٔ DI پیش از بازکردن پورت در `builder.Build()` شکست خورد. ۶ ثبت سرویس خطا دادند که به ۵ نوع حل‌نشده برمی‌گردند.

| وابستگی حل‌نشده | اولین مسیر مشاهده‌شده |
|---|---|
| `IActionPlanCatalogService` | `ActionPlanServiceImpl` و به‌طور غیرمستقیم `WebServicesServiceImpl` |
| `measureDomain.repository.MeasureRepository` | `MeasureServiceImpl` |
| `measureDomain.repository.MeasureCatalogRepository` | `MeasureCatalogServiceImpl` |
| `basicDomain.service.IUserService` | `UserRoleServiceImpl` |
| `IRemainingServiceQueries` | `UserServiceImpl` |

این فهرست فقط خطاهای قابل‌مشاهدهٔ فعلی است؛ بعد از رفع اولین وابستگی‌های هر زنجیره ممکن است موارد دیگری آشکار شوند. `MeasureRepository` و `MeasureCatalogRepository` در این زنجیره رابط‌اند، نه entityهای هم‌نام. ثبت صوری، alias کردن پیاده‌سازی‌های ناهم‌قرارداد یا خاموش کردن اعتبارسنجی جایگزین رفع واقعی نیست. اولویت پیشنهادی: سازگار کردن مصرف‌کنندهٔ `IUserService` در `UserRoleServiceImpl` با قرارداد محدود موردنیاز و بررسی زنجیرهٔ وابستگی آن؛ سپس قراردادهای repository و action catalog و اجرای دوبارهٔ probe.

## بازتولید

از دایرکتوری میزبان در بستهٔ استخراج‌شده، با SDK .NET 10 و Bash در لینوکس:

```bash
dotnet restore SemBackDotNet10.csproj
dotnet build SemBackDotNet10.csproj --no-restore --disable-build-servers
bash migration/verify-stage51-host.sh bin/Debug/net10.0/SemBackDotNet10.dll
```

اسکریپت در مسیر موقت و با محیط پاک اجرا می‌شود، SQL را به مقصد ساختگی loopback تنظیم می‌کند، مهاجرت startup را غیرفعال می‌کند و در صورت بالا آمدن سرور هم فقط روی loopback گوش می‌دهد. خروجی فعلی خطای اعتبارسنجی DI است؛ probe هیچ درخواست HTTP نمی‌فرستد. لاگ‌ها در `migration/verification/` هستند.

## حدود اعتبارسنجی

آزمون زندهٔ مرحلهٔ ۵۰ همچنان نیازمند SQL Server و یک پایگاه خالیِ اختصاصی است. HTTP، سیاست عملیاتی مجوز، schema واقعی و deployment تأیید نشده‌اند. رفتار نگاشت روزانهٔ Java هنوز از کد تولیدشدهٔ MapStruct تأیید نشده است. سورس اجرایی میزبان تغییر نکرد، endpoint نوشتنی یا نویسندهٔ انحراف به HTTP/DI وصل نشد و هیچ SQL، از جمله Stage42، اعمال نشد.
