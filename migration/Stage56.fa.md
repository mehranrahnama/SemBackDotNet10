# SemBack .NET 10 — مرحلهٔ ۵۶: جداسازی پرس‌وجوی اقدام از تغییر وضعیت برنامه‌ریزی

## تغییر و دلیل

- `actionDomain/repository/{IActionPlanRepository,ActionPlanEfRepository}.cs`: پرس‌وجوی `HasActiveSupremeLevelAction` به مخزن EF موجود منتقل شد. مطابق `EXISTS` در Java فقط شناسهٔ کاتالوگ، `DeleteStatus == false` و `AddToSupremeLevel == true` معیارند. برخلاف نام متد Java، هیچ فیلتر Strategy Object برای این پرس‌وجو وجود ندارد. پرس‌وجو از `DomainActionPlans` و فیلترهای عادی EF استفاده می‌کند، نه از مسیر `IgnoreQueryFilters()` دیگر متدها. شناسهٔ تهی مستقیماً `false` برمی‌گرداند.
- `actionDomain/service/{impl/ActionPlanServiceImpl,interf/IActionPlanService}.cs`: عملیات تغییر وضعیت از قرارداد سرویس عمومی ActionPlan جدا شد و وابستگی‌های مخصوص آن (`ActionPlanPlanningWriter`، `ActionTaskUrlBuilder` و `CartableStatusServiceImpl`) از سازنده حذف شدند. پرس‌وجوی `isAddToSupremeLevel` از مخزن موجود استفاده می‌کند. این تغییر به معنی read-only شدن همهٔ متدهای `IActionPlanService` نیست.
- `actionDomain/service/impl/ActionPlanPlanningStatusStager.cs`: سرویس مخصوص برنامه‌ریزی از همان کلیدهای وضعیت کارتابل استفاده می‌کند و staging را به writer می‌سپارد. `BusinessException` بدون تبدیل عبور می‌کند و خطاهای دیگر در همین فراخوانی به پیام کسب‌وکار موجود تبدیل می‌شوند. خطای احتمالی flush نهایی در واحد کار رخ می‌دهد؛ برابری زمان‌بندی خطاهای persistence با Java آزموده نشده است.
- `actionDomain/service/impl/ActionActPlanServiceImpl.cs` و `actionDomain/repository/ActionPlanPlanningWriter.cs`: ترتیب هر سه محل فراخوانی حفظ شد، از جمله فراخوانی اضافه برای شناسهٔ اصلی و فراخوانی برای کاتالوگ‌های بالادست. نویسنده قبل از آغاز کار باید همان instance از `DbContext` واحد کار را داشته باشد. انتخاب سطرها برای staging همچنان با کاتالوگ، Strategy Object و وضعیت حذف انجام می‌شود؛ تغییرات همان `TaskUrl`، `Confirmstatus` و `OutCome` هستند. Stager و writer `SaveChanges` یا commit مستقلی ندارند.

## تراکنش، مجوز و انتشار

`ActionPlanningUnitOfWork` تغییر نکرد. در کد فعلی اگر واحد کار مالک تراکنش باشد، flush نهایی و commit را انجام می‌دهد و در خطا rollback می‌کند. اگر تراکنش از قبل وجود داشته باشد، مالک بیرونی مسئول commit/rollback است. بررسی یکسان‌بودن context فقط به writer وضعیت مربوط است و جای آزمون یکپارچهٔ همهٔ مخزن‌های جریان را نمی‌گیرد.

در Java، endpoint برنامه‌ریزی با `@PreAuthorize` و `checkAccess` روی `requesturi` محافظت می‌شود. این بررسی کد، تطابق مجوز endpoint، عضویت سطح برنامه‌ریزی یا جداسازی tenant در .NET را اثبات نمی‌کند. مقدار Java از `taskUrl` تأمین می‌شود؛ سازندهٔ .NET به URL پایهٔ معتبر HTTP(S) نیاز دارد و در این مرحله هیچ مقدار پیش‌فرض یا اتصال DI جدیدی اضافه نشد. `Program.cs`، کنترلرها، SQL، تنظیمات، نگاشت‌های persistence و اسکریپت probe بدون تغییرند. مسیر نوشتن ثبت یا فعال نشده است. SQL مرحلهٔ ۴۲ همچنان نیازمند بازبینی DBA است و اجرا نشد.

## شواهد اجرا

- SDK `10.0.403`. Restore با feed محلی و `NuGetAudit=false` موفق بود؛ این اجرای ممیزی امنیت بسته‌ها نیست.
- Build کامل `SemBackDotNet10.csproj` موفق: **۰ خطا، ۵۶۸ هشدار**.
- `python migration/verify-stage56-source.py ../SemBackDotNet10-Stage55.zip .` (مسیر آرشیو را متناسب با محل آن بدهید): سه بررسی ایستای سورس موفق شدند.
- آزمون سخت‌گیرانهٔ میزبان با migration غیرفعال و مقصد محلی غیرقابل‌استفاده، با کد `134` قبل از listening متوقف شد. `ActionPlanPlanningWriter` دیگر در خطای DI گزارش نشد. موارد گزارش‌شده: `IUserService`، `MeasureCatalogRepository`، `MeasureRepository` و `IRemainingServiceQueries`.
- این مرحله آزمون رفتاری rollback، SQL Server، HTTP، یا مجوز/tenant اجرا نکرد. Build و بررسی ایستا معادل پذیرش عملیاتی نیستند.

## ادامهٔ پیشنهادی

ابتدا وابستگی‌های Measure را با رفتار واقعی Java و SQL مقایسه کنید؛ هر قرارداد خواندنی را در صورت امکان از writer جدا کنید و بدون ثبت وابستگی صوری، probe سخت‌گیرانه را تکرار کنید. پیش از اتصال مسیر برنامه‌ریزی، URL واقعی محیط، مجوز و tenant، و rollback سراسری پس از flush میانی را روی SQL Server آزمایشی خالی، موقت و صریحاً تعیین‌شده تأیید کنید.
