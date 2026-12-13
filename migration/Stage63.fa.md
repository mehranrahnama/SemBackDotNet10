# مرحلهٔ ۶۳ — قرارداد واقعی MapStruct و انتشار پیشرفت شاخص به والد

## نتیجه و محدودهٔ تغییر

این مرحله صرفاً قرارداد Java و محل اختلاف با .NET را راستی‌آزمایی می‌کند. هیچ فایل اجرایی محصول، پیکربندی DI، مسیر HTTP، پیکربندی امنیت یا SQL تغییر نکرد. مسیرهای ناقص فعال نشدند و SQL مرحلهٔ ۴۲ اجرا نشد.

## یافتهٔ اصلی: نام mapper با رفتار آن یکی نیست

پیاده‌سازی واقعی `MeasureActPlanMapper` از سورس اصلی با MapStruct `1.5.5.Final`، Lombok `1.18.42` و binding `0.2.0`، مطابق POM، با JDK 21 تولید شد. متد `copyDailyValueAndActualValue` فقط دو مقدار را منتقل نمی‌کند. آزمون همهٔ ۲۹ ویژگی قابل‌نوشتن JavaBean را به این صورت طبقه‌بندی کرد:

- **حفظ از مقصد:** `id`، `measure`، `month`.
- **کپی از مبدأ:** `active`، `actualValue`، `confirmstatus`، `correction`، `correctionActualValue`، `correctionDeadlineDate`، `correctionExecuter`، `correctionStartDateAction`، `dailyValue`، `deleted`، `deviation`، `measurePCN`، `monthPlanValue`، `ouCome`، `outCome`، `planValue` و `royalVisionActId`. `null` مبدأ در فیلدهای nullable می‌تواند مقدار قبلی مقصد را پاک کند.
- **پاک/بازنشانی:** `createdby`، `createddate`، `deleteFirstStatus`، `modifiedby`، `modifieddate`، `replanStatusForHistory`، `replannedForHistory` و `version`. این وضعیت شیء بلافاصله بعد از mapper است؛ وضعیت نهایی رکورد پس از auditing و flush بررسی نشده است.
- **URL:** `taskUrl` کپی می‌شود و در صورت وجود شناسهٔ مقصد، الگوی `entityId` عددی با شناسهٔ مقصد بازنویسی می‌شود. URL بدون الگو بدون تغییر می‌ماند. ورودی `base == null` مقصد را تغییر نمی‌دهد.

بنابراین جایگزینی این متد با انتساب `DailyValue` و `ActualValue` رفتار Java را حفظ نمی‌کند؛ انتقال کورکورانهٔ فیلدهای audit، version و وضعیت گردش‌کار هم تا روشن‌شدن اثر JPA و قواعد دسترسی نباید وارد مسیر نوشتن .NET شود.

## دو مسیر متفاوتِ «والد»

**انتشار پیشرفت شاخص:** در Java، `editDailyValues` با `@Transactional` تعریف شده است. پس از محاسبهٔ پیشرفت و مرحلهٔ مخصوص IRISA، برای شاخص‌هایی که `addToSupremeLevel` دارند، اجداد کاتالوگ در همان `planId` جست‌وجو می‌شوند. رکوردهای فعال از نظر حذف منطقی (`deleted = false`) با `month` مرتب می‌شوند. Java حداقل ۱۲ رکورد برای مبدأ و مقصد می‌خواهد و ۱۲ زوج نخست را **با اندیس** تطبیق می‌دهد، نه با برابری ماه؛ یکتایی و پیوستگی ماه‌ها در این متد بررسی نمی‌شود. مقصدها از mapper عبور کرده و در `saveAll` به repository سپرده می‌شوند. در .NET هم بدنهٔ کنترلر daily-value (که متد عمومی نیست) و هم نقاط ورود سرویس و انتشار به اجداد هنوز stub هستند. وجود helperهای preflight و batch به معنی فعال بودن pipeline انتشار نیست.

**فیلد `ParentId` در گزارش نقشهٔ استراتژی:** `dbo.Report_StrategyMap` ستون `b.parentId` را از `tblPerspective` برمی‌گرداند. repository دات‌نت نتیجهٔ procedure را در `StrategyMap` با نگاشت `[Column("parentid")] public int? ParentId` می‌خواند. این مسیر گزارش‌گیری خواندنی است و با انتشار پیشرفت شاخص یکی نیست. نتیجه فقط از سورس است: صحت خروجی روی SQL Server یا نمایش والد در React بررسی نشده است. وصلهٔ مرحلهٔ ۴۲ نیز procedure جداگانهٔ `Report_StrategyMapDashboard` را هدف می‌گیرد.

## شواهد و کار باقی‌مانده

چهار گروه آزمون اجرای mapper و چهار بررسی ایستای مسیرها موفق بودند. پیاده‌سازی تولیدشده و لاگ‌ها در `SemBackDotNet10/migration/verification/` و ابزار بازتولید در `Stage63MapStruct/` بایگانی شده‌اند. برنامهٔ .NET در این مرحله تغییر نکرد و دوباره build یا اجرا نشد. اجرای mapper مستقل، صحت Hibernate/SQL Server، rollback، مجوز مقاصد، جداسازی tenant، Keycloak، LDAP یا استقرار را ثابت نمی‌کند.

پیش از فعال‌سازی نوشتن، رفتار Java نسبت به audit و optimistic concurrency پس از flush، ماهِ تکراری/ناقص، والدهای بین سطح و tenant، و rollback کل دسته در صورت شکست یک والد بررسی شود. هر تفاوت عمدی با Java، مثلاً تطبیق براساس `Month` به‌جای اندیس، باید تصمیمی مستند با آزمون باشد. اجرای SQL مرحلهٔ ۴۲ تنها پس از تأیید DBA و روی پایگاه دورریختنیِ مشخص مجاز است. خطای React، LDAP `SqlNullValueException` و رقابت `MAX + 1` باز هستند.
