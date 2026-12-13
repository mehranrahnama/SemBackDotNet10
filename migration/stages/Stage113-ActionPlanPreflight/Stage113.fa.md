# Stage113 — آماده‌سازی درخواست و اعتبارسنجی ثبت برنامهٔ اقدام

مبنا: `SemBackDotNet10-Stage112-PcnSource.zip`. مرجع: `RequestActionPlanDto.java` و متدهای `create_V2` و `checkDatesValidation` از `ActionPlanServiceImpl.java` در `639b939e_sembackproject.zip`.

## تغییرات

- `actionDomain/controller/dto/RequestActionPlanDto.cs`: DTO خالی با قرارداد درخواست Java جایگزین شد؛ نام JSON فیلدها (از جمله `planingLevelId`، `confirmstatus`، `outCome`)، مقدارهای nullable، فهرست شناسه‌ها و نگاشت اهداف بالادستی حفظ شده‌اند.
- `actionDomain/domain/ActionPlanCreatePreflight.cs`: اعتبارسنجی خالص برای بازهٔ کاتالوگ، سال استخراج‌شده از `planPeriodId / 100` و هدف سالانه اضافه شد. هدف ۱۰۰٪ برای سال غیرپایانی در اقدام چندساله رد می‌شود. در مسیر تک‌ساله نبود هدف در این مرحله رد نمی‌شود. تاریخ‌های بدقالب یا نامعتبر با خطای تجاری بازگردانده می‌شوند و سال انتخابی باید در بازه باشد؛ به رفتار اتفاقی NullReference یا خطای تبدیل تکیه نشده است.
- برای فهرست غیرخالی فعالیت‌ها، حد شروع/پایان به‌شکل عددی مقایسه و پوشش دو سر بازه مطابق Java با برابری دقیق رشته بررسی می‌شود. بنابراین اختلاف صفر ابتدایی می‌تواند پوشش مرزی را رد کند. قواعد تجاری دیگری مانند عدم وجود فاصله بین فعالیت‌ها اضافه نشده است.

## وضعیت اجرا و موارد باقی‌مانده

- کامپایل متمرکز دو فایل تغییرکرده با Roslyn از SDK `10.0.403`، مراجع .NET 10 و اسمبلی مرحلهٔ ۱۰۸ موفق شد؛ این بررسی جایگزین Build یکپارچه نیست. Build کامل و اجرای میزبان در این مرحله انجام نشدند. در Stage112 تلاش Restore به سقف زمان خورده بود.
- اعتبارسنج هنوز به `create_V2` یا endpoint وصل نیست. مسیر ثبت تراکنشی، کنترل دسترسی سطح برنامه‌ریزی، بررسی تکراری بودن، ثبت فعالیت‌ها و ذخیرهٔ PCN باید قبل از فعال‌کردن ثبت منتقل شوند.
- تست جدید اضافه یا اجرا نشد. هیچ تغییری در EF، SQL یا مجوزها اعمال نشد و `db.sql` اجرا یا import نشد.

## بازتولید Build کامل

از ریشهٔ ZIP استخراج‌شده، با .NET SDK 10 و منبع NuGet مجاز محیط خود:

```sh
dotnet restore SemBackDotNet10/SemBackDotNet10.csproj
dotnet build SemBackDotNet10/SemBackDotNet10.csproj --no-restore
```

بررسی صحت فایل: `sha256sum -c SemBackDotNet10-Stage113-ActionPlanSource.zip.sha256`.
