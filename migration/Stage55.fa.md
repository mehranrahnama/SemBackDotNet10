# مرحلهٔ ۵۵ — جدا کردن مسیر Action از سرویس نظر

## تغییر

فقط `actionDomain/service/impl/ActionPlanServiceImpl.cs` تغییر اجرایی کرد: سازنده به‌جای `CommentService`، مستقیماً `CommentRepository` موجود و از قبل ثبت‌شده را می‌گیرد. تنها مصرف سرویس در این کلاس، فراخوانی `GetRepository()` بود و پیاده‌سازی موجود این متد همان مخزن تزریق‌شده را برمی‌گرداند. امضا و رفتار `GetCommentRepository()` حفظ شده‌اند. `Program.cs`، کنترلر و ذخیره‌سازی نظر، ثبت‌های میزبان و تنظیم اعتبارسنجی تغییر نکرده‌اند.

## مقایسه با Java و علت ثبت نکردن CommentService

در Java نیز accessor سرویس Action مخزن نظر را از `CommentService.getRepository()` می‌گیرد. اما ثبت کل سرویس در ASP.NET فقط یک تغییر سازنده نیست: `CommentController` به همان سرویس برای ایجاد، ویرایش، قفل و فهرست‌کردن نظر وابسته است. مسیر فهرست Java در صورت تفاوت شناسهٔ مؤلف و کاربر جاری، رکورد را قفل و ذخیره می‌کند؛ .NET نیز این رفتار را در `GetCommentByParam` دارد. بنابراین نباید آن مسیر را صرفاً خواندنی فرض کرد.

`ICommentAuditContext` باید شناسهٔ کاربر جاری و اطلاعات مؤلف را تهیه کند. `db.sql` برای `tblComment`، `createdBy` و `modifiedBy` را به `tblUser` مرتبط می‌کند. `CommentPersistenceSession` در `Data/HistoryPersistence.cs` مقدار `user_id` را از principal می‌خواند و در `Save` بلافاصله `SaveChanges` می‌زند. این مشاهدات به‌تنهایی tenant/مالکیت مؤلف یا رکورد، مجوز مسیر، اتمی بودن قفل چند رکورد، یا rollback را ثابت نمی‌کند. هیچ audit adapter یا ثبت `CommentService` اضافه نشد و دسترسی هیچ مسیر نوشتنی تغییر نکرد.

## شواهد

- Restore کامل با SDK `10.0.403` و منابع محلی موجود و موقت موفق شد. فایل پروژه و نسخه‌های اعلام‌شده تغییر نکردند. `NuGetAudit=false` به‌کار رفت؛ این نتیجه ممیزی بسته نیست.
- Build کامل: موفق، ۰ خطا، ۵۶۸ هشدار.
- آزمون تطبیق با آرشیو ۵۴ تأیید کرد که فقط فیلد، پارامتر، مقداردهی و accessor مربوط به همان مخزن تغییر کردند؛ کنترلر، ثبت‌ها، persistence، فایل پروژه و اسکریپت probe بدون تغییرند.
- همان `migration/verify-stage51-host.sh` با validation سخت‌گیرانه و مهاجرت آغازین خاموش اجرا شد: خروج ۱۳۴ پیش از باز شدن پورت. در خطاهای عدم resolve، `CommentService` با `ActionPlanPlanningWriter` جایگزین شد؛ چهار وابستگی `MeasureRepository`، `MeasureCatalogRepository`، `IUserService` و `IRemainingServiceQueries` همچنان گزارش می‌شوند. این نتیجه فقط موانع قابل مشاهده در این اجرا را نشان می‌دهد.

## گام بعدی

مسیرهای `ActionPlanPlanningWriter` را جداگانه بررسی کنید: این کلاس هم پرس‌وجوی برنامه‌ریزی و هم تغییر tracked entity را انجام می‌دهد و خودش flush یا transaction ندارد. پیش از وصل‌کردن مسیر تغییر، مرز تراکنش و rollback در caller، مجوز و tenant، و تنظیم `ActionTaskUrlBuilder` را با Java تطبیق دهید. فعلاً ثبت جدیدی برای این دو کلاس اضافه نشده است.

هیچ SQL اجرا نشد؛ هیچ مسیر نوشتنی وصل یا فعال نشد. HTTP، SQL Server، مجوزهای تولید و deployment تأیید نشده‌اند. لاگ‌ها در `migration/verification/Stage55.*.log` قرار دارند.
