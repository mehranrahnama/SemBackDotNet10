# مرحلهٔ ۴۸ — پیش‌نمایش انتشار انحراف به شاخص‌های والد

## رفتار تأییدشده از روی سورس Java

- `MeasureActPlanServiceImpl.editDeviation` (حدود خط ۱۳۴۵، با `@Transactional(rollbackFor = Exception.class)`) فقط انحراف مبدأ را عوض می‌کند و به `propagateDeviationAndCorrectionToUpperLevels` می‌سپارد. همین تابع از مسیر اقدام اصلاحی نیز فراخوانی می‌شود؛ این مرحله کل مسیر ویرایش اقدام اصلاحی را مهاجرت نمی‌دهد.
- `propagateDeviationAndCorrectionToUpperLevels` شرط `addToSupremeLevel` را بررسی می‌کند؛ `MeasureCatalogRelationServiceImpl.findAncestorIds(leafId, planId)` زنجیرهٔ همان برنامه را طی می‌کند و چندوالدی و چرخه را رد می‌کند. `MeasureActPlanRepository.findAllByMeasureCatalogIdInAndPlanIdAndMonth` با شرط `deleted = false` فقط ردیف‌های موجودِ هم‌برنامه و هم‌ماه را می‌گیرد. نبود ردیف در یک والد به ساخت ردیف منجر نمی‌شود و وجود ردیف در اجداد دورتر مستقل است.
- کپیِ صریح Java شامل `deviation`، `correction`، `correctionStartDateAction`، `correctionDeadlineDate`، `correctionExecuter` و `correctionActualValue` است؛ مقدار null هم کپی می‌شود. `actualValue`، `dailyValue` و `taskUrl` در این تابع صریحاً تغییر نمی‌کنند. فیلدهای ممیزی و رفتار ORM در زمان ذخیره خارج از این پیش‌نمایش‌اند.
- `db.sql`: جدول `dbo.tblDimMeasureActPlan` این ستون‌ها را دارد؛ شناسهٔ مجری `int`، تاریخ‌ها `datetime` و مقدار واقعی اقدام اصلاحی `decimal(22,4)` هستند. جدول `dbo.tblDimMeasureCatalogRelation` شامل ستون‌های `PlanId`، `MainMeasureCatId` و `RelatedMeasureCatId` است. خواندن dump به معنی تأیید ساختار محیط استقرار نیست.

## انتشار مقادیر روزانه: رفتار صریح و بخش تأییدنشده

در `MeasureActPlanServiceImpl` (حدود خطوط ۱۲۵۶–۱۳۰۰) مسیر روزانه برای هر شاخص والد، ۱۲ ردیف نخست فهرست‌های مرتب‌شده را بر اساس اندیس جفت می‌کند و `MeasureActPlanMapper.copyDailyValueAndActualValue` را فراخوانی می‌کند؛ این مسیر با انتشار تک‌ماه انحراف یکی نیست. در `MeasureActPlanMapper.java` نگاشت `dailyValue` و `actualValue` صریح است؛ `id`، `measure` و `month` صریحاً نادیده گرفته می‌شوند. در `@AfterMapping rewriteTaskUrlEntityId`، اگر URL مبدأ و شناسهٔ مقصد هر دو non-null باشند، همهٔ تطابق‌های `entityId=\\d+` با شناسهٔ مقصد بازنویسی می‌شوند. این شرط در callback ثابت می‌کند چه موقع بازنویسی انجام می‌شود، اما مشخص نمی‌کند در حالت URL تهی، نگاشت ضمنی قبل از callback دقیقاً چه می‌کند. همین‌طور `clearAuditFields` یک `@AfterMapping` روی مقصد `MeasureActPlan` است؛ نباید بدون دیدن mapper تولیدشده آن را صرفاً مخصوص `clone` فرض کرد. کلاس تولیدشده یا اجرای Java برای تأیید مجموعهٔ نهایی setters، ترتیب hookها، اثر null و رفتار Hibernate بررسی اجرایی نشد؛ هیچ مسیر نوشتن روزانه اضافه نشد.

## تغییر .NET و اعتبارسنجی

`measureDomain/service/impl/MeasureDeviationPropagation.cs` یک helper داخلی و بدون IO برای محاسبهٔ تغییر پیشنهادی مبدأ و والد است. داده‌های ورودی باید از رکوردهای ذخیره‌شده و پس از احراز مستقل مجوز مبدأ بیایند. ساختار چندوالدی، چرخه، والدِ فاقد tenant معتبر یا خارج از tenant، مقصد واجد شرایطِ خارجی یا فاقد tenant، و تکرار شناسهٔ مقصد رد می‌شوند. این کنترل‌ها جایگزین مجوز نوشتن نیستند. رد ماه خارج از ۱–۱۲ هنگام انتشار و بررسی tenantها محدودیت‌های محافظه‌کارانهٔ افزوده‌اند، نه ادعای برابری کامل با Java. هیچ ثبت در DI، اتصال به کنترلر، تغییر EF/SQL یا ذخیره‌ای اضافه نشده است.

- Build مستقل `Stage48Smoke/Smoke.csproj`: صفر خطا و هشدار؛ ۱۵ بررسی در حافظه موفق. فرمان ترکیبی اولیه پس از Build به محدودیت زمانی محیط رسید؛ DLL مستقل سپس با موفقیت اجرا شد.
- اجرای مجدد DLL مستقل Stage47: همهٔ ۲۰ بررسی SQLite موفق. این اجرا Build مجدد Stage47 یا اجرای SQL Server نبود.
- Build کامل، DI واقعی، HTTP، SQL Server، مجوز نهایی، rollback و هم‌زمانی تأیید نشدند؛ Restore کامل در Stage48 تکرار نشد و محدودیت مستند Stage47 باقی است. SQL مرحلهٔ ۴۲ اعمال نشد و نیازمند بررسی DBA و تأیید schema است.

## گام بعدی پیش از فعال‌سازی

mapper تولیدشدهٔ Java را برای مسیر روزانه بررسی کنید. برای انحراف، خواندن داده‌های مبدأ و والد و احراز مجوز را داخل همان تراکنشِ ذخیره انجام دهید؛ تغییر مبدأ و والد باید اتمیک باشد. قبل از فعال‌سازی HTTP، روی SQL Server آزمایشی برگشت کامل در شکست مقصد، جلوگیری از نوشتن بین tenantها و رقابت تغییر هم‌زمان رکوردها، عضویت یا رابطهٔ والد را بررسی کنید.
