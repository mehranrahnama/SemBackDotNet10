# Stage112 — تکمیل مسیر محاسبهٔ PCN در ActionDomain

مبنای سورس: `SemBackDotNet10-Stage111-ValidationSource.zip`. مرجع رفتار: `639b939e_sembackproject.zip` (SHA-256: `8eba14a782e52b89474ac2702e3169e03d8310a2139ac662f09a04de1cacfddb`).

## تغییرات
- `actionDomain/domain/ActionPlanDomainService.cs`: جایگزینی TODO سالانه با `calculateYearPcnByPlanId`؛ استفاده از محاسبه‌گر موجود، حفظ ترتیب شناسه‌های دوره و استفاده از خطای تجاری موجود. این متد فقط محاسبه می‌کند و چیزی ذخیره نمی‌کند.
- `actionDomain/model/dto/YearPcn.cs`: جایگزینی DTO خالی با record شامل درصد شروع و پایان سال، مطابق فیلدهای Java.
- `actionDomain/domain/ActionActPlanPlanningCalculator.cs`: محاسبهٔ هر دو قطعه پیش از اعمال `PlanValue`، تا خطای عددی در حین محاسبه برنامه‌ها را نیمه‌به‌روزشده نگذارد. ترتیب ورودی، مرز نخستین ماه ۱۲، سیاست گرد کردن و مقصد نهایی قطعه حفظ شده‌اند.
- تک‌سال در Java لزوماً ۱۰۰٪ نیست و مقدار هدف ورودی را حفظ می‌کند. توزیع ماهانه نیز از مقدار شروع به هدف می‌رسد؛ درصد ثابت از ۱۰۰ میان ماه‌ها تقسیم نمی‌شود. اختلاف عمدی قبلی با Java در رد مقدار خارج از Int32 در مسیر ماهانه حفظ شده است.

## محدودیت‌ها و اعتبارسنجی
- مسیر کامل `create_V2` در `ActionPlanServiceImpl` همچنان TODO دارد؛ Stage112 اتصال به سرویس دامنه است، نه تکمیل endpoint ثبت یا مسیر تراکنشی. مسیری که `calculateYearPcnFromPlanValues` را اجرا می‌کند تغییر نکرد.
- .NET SDK نسخهٔ `10.0.403` در دسترس بود. Restore فقط از feed محلی Stage111، با کش و مسیر موقت جداگانه، بعد از ۴۶ ثانیه با کد ۱۲۴ متوقف شد؛ خطای تشخیصی NuGet ثبت نشد. Build کامل در نتیجه اجرا نشد. تلاش Roslyn برای کامپایل فقط فایل‌های PCN با ارجاع به اسمبلی Stage108 نیز بعد از ۱۸ ثانیه با کد ۱۲۴ متوقف شد و خروجی کامپایل نداد. بنابراین موفقیت کامپایل یا اجرا تأیید نشده است.
- طبق درخواست تستی اضافه یا اجرا نشد. `db.sql` اجرا یا import نشد؛ EF، SQL و مجوزها تغییر نکردند.

## بازتولید
از ریشهٔ سورس استخراج‌شده، با SDK دات‌نت ۱۰ و منبع NuGet مجاز محیط خود:

```sh
dotnet restore SemBackDotNet10/SemBackDotNet10.csproj
dotnet build SemBackDotNet10/SemBackDotNet10.csproj --no-restore
```

برای بررسی فایل دریافتی در کنار فایل checksum: `sha256sum -c SemBackDotNet10-Stage112-PcnSource.zip.sha256`.
