# UserAgentReadme — راهنمای شناخت و استفاده از Monsajem.Incs برای ساخت پروژه‌های جدید

> **هدف:** نقطهٔ شروع واحد برای دستیارهای برنامه‌نویسی و توسعه‌دهندگانی که می‌خواهند از قابلیت‌های موجود کتابخانهٔ Monsajem.Incs در یک پروژهٔ جدید استفاده کنند. این سند راهنمای مصرف APIهاست، نه دستورالعمل توسعه یا نگهداری خود مخزن.

## 1. هویت و محدوده

- مخزن: https://github.com/rootflood/Incs
- شاخهٔ بررسی‌شده: main
- محدوده: پوشهٔ Monsajem_incs و تمام زیرشاخه‌های آن؛ پوشه‌های Tests و Benchmarks در این بررسی جزو محدوده نیستند.
- شناسهٔ درخت Git هنگام تهیهٔ سند: c6fb7a65cf594244886c2682fbcf8301e82b2813
- تاریخ بررسی: 2026-12-24
- پروژهٔ اصلی: Monsajem_incs/Monsajem_incs.csproj
- Target Framework: net8.0

در محدودهٔ بررسی‌شده، درخت Git شامل حدود 557 فایل، 428 فایل C#، 94 فایل README و یک فایل پروژهٔ اصلی است. این اعداد فقط مشخصات نسخهٔ بررسی‌شده‌اند و با تغییر مخزن ممکن است عوض شوند.

### نحوهٔ استفادهٔ دستیار هوش مصنوعی از این فایل

وقتی کاربر می‌خواهد با کمک Monsajem.Incs یک نرم‌افزار، سرویس، ساختار داده یا قابلیت جدید بسازد:

1. ابتدا همین فایل را بخوان و قابلیت موردنیاز را در فهرست ماژول‌ها پیدا کن.
2. README تخصصی همان ماژول را باز کن؛ لینک‌های دقیق در بخش 13 آمده‌اند.
3. در صورت نیاز فایل‌های C# مرتبط را بررسی کن تا امضا، سازنده، نوع پارامترها و رفتار واقعی API تأیید شود.
4. پیش از نوشتن پیاده‌سازی جدید، مشخص کن آیا کتابخانه از قبل همان قابلیت یا جزء نزدیک به آن را دارد.
5. API عمومی و سطح‌بالا را به اجزای داخلی ترجیح بده. آرایه‌های پشتیبان، BasicActions، KeysInfo یا سایر جزئیات داخلی را مستقیماً دست‌کاری نکن مگر توسعهٔ خود کتابخانه صریحاً هدف باشد.
6. بین «قابلیت مستندشده»، «قابلیت بررسی‌شده در سورس» و «قابلیت آزمایش‌شده در زمان اجرا» تفاوت بگذار. این فایل به‌تنهایی اثبات نمی‌کند تمام Buildها یا تست‌ها اجرا شده‌اند.
7. اگر سند با سورس همان شاخه تعارض داشت، سورس فعلی مرجع نهایی است؛ سپس این فایل باید با واقعیت جدید تطبیق داده شود.
8. قابلیت‌های ناقص یا پرخطر در بخش 11 مشخص شده‌اند؛ از آن‌ها بدون بررسی سورس و تست مخصوص استفاده نکن.

این سند جایگزین README تخصصی یا سورس نیست و تضمین نمی‌کند تمام اجزا در همهٔ محیط‌ها مانند Linux، macOS، Browser، WebAssembly یا AOT مناسب باشند.

## 2. اتصال پروژهٔ جدید به کتابخانه

پروژهٔ اصلی یک Class Library در .NET 8 است. برای استفاده از سورس همین مخزن، راه معمول افزودن آن به پروژهٔ جدید Project Reference است:

~~~xml
<ItemGroup>
  <ProjectReference Include="مسیر-نسبی-به/Monsajem_incs/Monsajem_incs.csproj" />
</ItemGroup>
~~~

وابستگی‌های اعلام‌شده در فایل پروژه:

- Microsoft.AspNetCore.Components.WebAssembly نسخهٔ 7.0.15
- System.Reflection.Emit نسخهٔ 4.7.0

ویژگی‌ها و ملاحظات پروژه:

- AllowUnsafeBlocks فعال است.
- Target Framework برابر net8.0 است.
- Optimize در فایل پروژه حتی برای پیکربندی Release برابر false تنظیم شده است؛ بنابراین برای نتیجه‌گیری دربارهٔ کارایی صرفاً به نام Release تکیه نکن و تنظیمات Build و Benchmark واقعی را بررسی کن.
- کل BasicFrameWorks/Network/websocket-sharp از Compile پروژه حذف شده است.
- فایل BasicFrameWorks/Network/WebService/WebService_Sharp.cs از Compile حذف شده است.
- WASM/Resorces/Monsajem.cs خروجی تولیدشده از T4 است و در کنار منابع زیر WASM/Resorces/Resorces قرار دارد.

هنگام افزودن Project Reference، Target Framework پروژهٔ مصرف‌کننده باید سازگار باشد. برای بخش WASM وابستگی‌های WebAssembly و JavaScript Interop را نیز در نظر بگیر.

## 3. نقشهٔ کلی قابلیت‌ها

ساختار اصلی Monsajem_incs دو بخش دارد:

| بخش | کاربرد |
|---|---|
| BasicFrameWorks | ابزارهای پایهٔ .NET: ساختار داده، دیتابیس، Serialization، شبکه، HTTP، تولید کد و ابزارهای کمکی |
| WASM | اتصال مرورگر/WebAssembly، DOM، ارتباط JavaScript، View/Page، منابع UI و کلاینت مرورگر |

### انتخاب سریع ماژول

| نیاز | نقطهٔ شروع |
|---|---|
| دنباله با درج/حذف زیاد در وسط | Collection.Array.TreeBased.Array<T> |
| آرایهٔ عادی با ظرفیت قابل افزایش | Collection.Array.ArrayBased.DynamicSize.Array<T> |
| آرایه با ظرفیت ثابت | Collection.Array.ArrayBased.FixedSize.Array<T> |
| دنبالهٔ بزرگ قطعه‌بندی‌شده | Collection.Array.ArrayBased.Hyper.ArrayHuge<T> |
| نمای ایندکس‌پذیر روی دادهٔ موجود | Collection.Array.Base.IPointerArray<T> |
| Dictionary مرتب بر اساس Key | Collection.Dictionary<TKey,TValue> |
| مجموعهٔ ذخیره‌شده روی Stream | Collection.StreamCollection<T> |
| Dictionary ذخیره‌شده روی Stream | Collection.StreamDictionary<TKey,TValue> |
| Cache نتیجه بر اساس Key | Collection.Cache.Cache<TOutput,TKey> |
| تبدیل نوع‌های سفارشی | Convertors.ConvertorFromTo |
| جدول موقت در حافظه | Database.ArrayTable<TValue,TKey> |
| جدول پایدار فایل‌محور | Database.DirectoryTable.DirectoryTable<TValue,TKey> |
| ذخیرهٔ جداگانهٔ هر رکورد با Key | Database.KeyValue.DirBased.Table<TValue,TKey> |
| جدول روی Stream متعلق به برنامه | Database.Stream.StreamTable<TValue,TKey> |
| همگام‌سازی تغییرات جدول | Database.Base + Network یا CDN extensions |
| Serialize/Deserialize | Serialization |
| ارتباط TCP با دادهٔ Typed | Net.Tcp.Client و IAsyncOprations |
| ساخت لایهٔ انتقال جدید | Net.Base.Socket.ClientSocket<TAddress> |
| HTTP Listener ساده و Route | HttpService.Service |
| تولید DynamicMethod/Delegate | DynamicAssembly.DynamicMethodBuilder |
| ساخت Type در زمان اجرا | DynamicAssembly.TypeBuilder |
| کنترل هم‌زمانی و Taskها | Async.Locker<T>، AsyncTaskQueue و Task_EX |
| Parsing/Scanning ترکیبی | Pattern.Function<T> |
| UI مرورگر و WebAssembly | WASM، MonsajemDomHelpers و Monsajem_Views |

## 4. ساختارهای داده و Datawork

ریشهٔ این ماژول BasicFrameWorks/Datawork است. Namespaceهای پرتکرار:

- Monsajem_Incs.Collection
- Monsajem_Incs.Collection.Array
- Monsajem_Incs.Collection.Cache
- Monsajem_Incs.Database
- Monsajem_Incs.Serialization
- Monsajem_Incs.Convertors

### 4.1. خانوادهٔ Array

قرارداد Array بر اساس Length، Indexer، Insert(value, position)، DeleteByPosition(position)، پیمایش و عملیات Copy/Range است. ترتیب آرگومان درج مهم است: ابتدا مقدار و سپس موقعیت.

#### TreeBased.Array<T>

- Namespace: Monsajem_Incs.Collection.Array.TreeBased
- نوع اصلی: Array<T>
- ساختار: درخت AVL با نگهداری اندازهٔ زیر‌درخت‌ها برای دسترسی ایندکسی.
- کاربرد: درج و حذف مکرر در نقاط مختلف دنباله، بدون جابه‌جایی همهٔ عناصر بعدی.
- عملیات: Indexer، Insert(value, position)، DeleteByPosition(position)، BinaryInsert(value)، BinaryDelete(value) و Enumeration.
- پیچیدگی مستندشده برای دسترسی/درج/حذف ایندکسی در حالت متعادل O(log n) و پیمایش O(n) است.
- BinaryInsert و BinaryDelete فقط زمانی معتبرند که دنباله طبق Comparer مرتب نگه داشته شود.

~~~csharp
using Monsajem_Incs.Collection.Array.TreeBased;

var values = new Array<int>();
values.Insert(10, 0);
values.Insert(30, 1);
values.Insert(20, 1);

int middle = values[1]; // 20
values.DeleteByPosition(0);
~~~

#### DynamicSize.Array<T>

- Namespace: Monsajem_Incs.Collection.Array.ArrayBased.DynamicSize
- کاربرد: آرایهٔ درون‌حافظه‌ای معمولی با رشد و کاهش خودکار ظرفیت.
- دسترسی و Indexer مستقیم از backing array و معمولاً O(1) هستند.
- Append معمولاً amortized O(1) است؛ درج/حذف در وسط به‌دلیل جابه‌جایی عناصر O(n) است.
- سازندهٔ بدون آرگومان در README مقدار پیش‌فرض MinCount = 500 دارد؛ MinCount حاشیهٔ ظرفیت هنگام Resize است.

~~~csharp
using Monsajem_Incs.Collection.Array.ArrayBased.DynamicSize;

var items = new Array<int>(64);
items.Insert(10, 0);
items.Insert(20, 1);
int value = items[0];
~~~

#### FixedSize.Array<T>

- Namespace: Monsajem_Incs.Collection.Array.ArrayBased.FixedSize
- کاربرد: ظرفیت مشخص و غیرقابل‌افزایش.
- IsFull وضعیت پر بودن را نشان می‌دهد.
- درج بیش از ظرفیت، OverflowException ایجاد می‌کند.
- برای ظرفیت قابل‌تغییر از DynamicSize استفاده کن.

#### Hyper.ArrayHuge<T>

- Namespace: Monsajem_Incs.Collection.Array.ArrayBased.Hyper
- نوع راحت‌تر: ArrayHuge<T>
- کاربرد: یک دنبالهٔ منطقی بزرگ که داده‌ها در چند آرایهٔ داخلی نگهداری می‌شوند.
- این ساختار درون‌حافظه‌ای و قطعه‌بندی‌شده است؛ به‌خودی‌خود Disk-backed یا Memory-mapped نیست.
- برای تنظیم دقیق‌تر، نوع عمومی Array<T> همین Namespace سازندهٔ پارامتری دارد؛ MinCount، Sub و MinSub اندازه و عمق قطعه‌بندی را کنترل می‌کنند.
- پارامترها را با بارکاری واقعی Benchmark کن.

#### Array base و IPointerArray<T>

- Namespace: Monsajem_Incs.Collection.Array.Base
- IPointerArray<T> یک نمای مدیریت‌شده و ایندکس‌پذیر روی منبع است؛ برخلاف نامش unmanaged pointer نیست و حافظه را Pin نمی‌کند.
- از Array یا IArray<T> می‌توان به آن تبدیل شد.
- این View هنگام ساخت الزاماً کل داده را کپی نمی‌کند.
- Browse(selector) نمایی می‌سازد که مقدار انتخابی را هنگام خواندن Indexer محاسبه می‌کند؛ ToArray() برای Materialize کردن خروجی است.
- عملیات Range مانند Reverse، SkipPosition، SkipFrom، SkipTo، SkipFirst، SkipLast، Pop و BinaryDelete وجود دارند؛ معنای دقیق مرزها را پیش از استفاده در الگوریتم‌های حساس تست کن.
- README این ماژول یک ایراد شناخته‌شده در operator + گزارش می‌کند: طول خروجی جمع دو View به‌درستی مقداردهی نمی‌شود. به Concatenation و Insert(IPointerArray) بدون تست تکیه نکن.

این View برای APIهایی که به ورودی ایندکس‌پذیر نیاز دارند مفید است؛ اما آن را با Span<T>، Memory<T> یا اشاره‌گر واقعی یکی فرض نکن.

#### Array extensionها

- Namespace: Monsajem_Incs.Collection.Array
- شامل Insert، BinaryInsert، BinaryDelete، From، To، Pop و پیمایش آرایه‌های چندبعدی است.
- From و To در این Extensionها Array جدید می‌سازند؛ Zero-copy View نیستند.
- Binary عملیات‌ها فرض می‌کنند ورودی طبق Comparer مرتب است.
- درج و حذف در CLR Array معمولی عناصر را جابه‌جا می‌کند و می‌تواند O(n) باشد.

#### Array.StreamBased

کلاس پیشنهادی Array.StreamBased.Array<T> در فایل فعلی Comment شده و پیاده‌سازی فعال و قابل استفاده‌ای نیست. برای Stream-backed collection از StreamCollection<T> استفاده کن.

### 4.2. Ordered Dictionary

- Namespace: Monsajem_Incs.Collection
- نوع: Dictionary<TKey,TValue> و Interface متناظر.
- سازنده دو آرایهٔ هم‌تراز می‌گیرد: IArray<TKey> برای Keys و IArray<TValue> برای Values.
- Keyها طبق Binary Search و Comparer مرتب نگه داشته می‌شوند؛ مقدار هر Key در همان موقعیت آرایهٔ Values قرار دارد.
- عملیات مهم: Add، AddIfNotExist، Remove، TryGetValue، Indexer بر اساس Key و Position، ContainsKey، GetValue و Generic Enumeration.
- Add برای Key تکراری Exception می‌دهد.
- Indexer بر اساس Key برای Key ناموجود Exception می‌دهد؛ برای Lookup اختیاری از TryGetValue استفاده کن.
- Keys و Values عمومی‌اند؛ طول و ترتیب آن‌ها باید همواره هم‌تراز بماند.
- Enumeration از نوع Generic کار می‌کند؛ پیاده‌سازی Non-generic IEnumerable.GetEnumerator() در سورس فعلی NotImplementedException می‌دهد.
- Clear داخلی در سورس فعلی پیاده‌سازی نشده است؛ آن را API آماده فرض نکن.
- این Dictionary جایگزین کامل System.Collections.Generic.Dictionary نیست؛ مزیت آن ترتیب مرتب و امکان انتخاب Array پشتیبان است.

~~~csharp
using Monsajem_Incs.Collection;
using Monsajem_Incs.Collection.Array.TreeBased;

var keys = new Array<int>();
var values = new Array<string>();
var dictionary = new Dictionary<int, string>(keys, values);

dictionary.Add(10, "ten");
dictionary.Add(30, "thirty");
dictionary.Add(20, "twenty");

string result = dictionary[20];
~~~

### 4.3. Stream-backed Collections

#### StreamCollection<T>

- Namespace: Monsajem_Incs.Collection
- سازنده: StreamCollection<T>(System.IO.Stream stream, int MinCount = 5000).
- پیاده‌سازی عمومی Array-like است؛ هنگام Insert/Set مقدار را با Serializer کتابخانه به byte تبدیل می‌کند و هنگام Get آن را Deserialize می‌کند.
- مالکیت و بستن Stream با فراخواننده است؛ تا زمان استفاده Collection آن را باز نگه دار.
- برای فرمت ذخیرهٔ طولانی‌مدت، Version marker و راهبرد بازیابی/Backup در لایهٔ برنامه تعریف کن.

#### StreamCollection غیر Generic

- در همان Namespace، StreamCollection غیر Generic داده‌های byte[] را روی Stream می‌چیند.
- از Header و لینک رکوردها و Gapهای آزاد استفاده می‌کند.
- DeleteFrom و MakeSameNew در وضعیت فعلی کامل نیستند؛ قبل از اتکا به این عملیات‌ها سورس و تست را بررسی کن.

#### StreamDictionary<TKey,TValue>

- Namespace: Monsajem_Incs.Collection
- سازنده: StreamDictionary<TKey,TValue>(Stream, MinCount = 5000).
- Keyها در TreeBased Array و Valueها در StreamCollection نگهداری می‌شوند.
- از Add، Remove، Indexer و TryGetValue خود Dictionary استفاده کن؛ آرایه‌های داخلی را جداگانه دست‌کاری نکن.
- Stream باید تا پایان عمر Dictionary باز بماند.

#### StreamController

- Namespace: Monsajem_Incs.DataWork
- یک Stream را Wrap می‌کند و ابتدای آن Header ثابت رزرو می‌کند.
- Position و Length از ابتدای ناحیهٔ داده محاسبه می‌شوند؛ GetHeader و SetHeader برای Header هستند.
- Stream زیرین باید عملیات Read/Write/Seek/SetLength/Flush موردنیاز را پشتیبانی کند.

### 4.4. Cache

Namespace: Monsajem_Incs.Collection.Cache

دو Cache متفاوت وجود دارد؛ ترتیب Genericها مهم است:

#### Cache<TOutput,TKey>

- فایل: CacheX1.cs
- برای وقتی که Key را از قبل در اختیار داری.
- API اصلی: Get(key, factory).
- Cache از یک Dictionary مرتب استفاده می‌کند.
- MaxCache بیشترین تعداد نتایج نگهداری‌شده را محدود می‌کند.
- CanCache در هر Instance و Cache.CanCacheInAll به‌صورت Static سراسری Cache را روشن/خاموش می‌کنند.
- برای یک Key، اگر محاسبه‌ای در حال اجرا باشد، فراخوانی‌های بعدی منتظر همان نتیجه می‌مانند (single-flight per key). محاسبات Keyهای متفاوت بیرون از Lock محاسبه می‌شوند.
- در صورت Exception در Factory، انتظارکنندگان همان Exception را می‌بینند و درخواست بعدی می‌تواند محاسبه را دوباره آغاز کند.
- GetConvert<T> و DontCacheGetConvert<T> نیز وجود دارند.

~~~csharp
using Monsajem_Incs.Collection.Cache;

var cache = new Cache<string, int>();
string label = cache.Get(12, () => "Item-" + 12);
~~~

#### Cache<TInput,TOutput,TKey>

- فایل: CacheHardDrive.cs
- سازنده: Cache<TInput,TOutput,TKey>(converter, getKeyInput, keyComparer = null).
- برای وقتی که ورودی دارد و Key از طریق تابع Selector استخراج می‌شود.
- Get(input)، Get(key, factory)، Get(TInput[]) و GetUnsafe(IPointerArray<TInput>) دارد.
- نام فایل CacheHardDrive.cs گمراه‌کننده است: پیاده‌سازی فعلی این کلاس درون حافظه و بر پایه Dictionary است؛ Disk persistence انجام نمی‌دهد.
- APIهای Batch ورودی‌ها را بر اساس Key مرتب می‌کنند؛ خروجی Batch لزوماً با ترتیب اولیهٔ ورودی‌ها هم‌ردیف نیست. قبل از استفاده به‌عنوان جایگزین positional ورودی، ترتیب را بررسی کن.
- GetUnsafe نیازمند ورودی از قبل مرتب‌شده طبق Key است و پیش‌شرط آن بر عهدهٔ فراخواننده است.
- برای این کلاس، محاسبات معمول Get(input) داخل Lock انجام می‌شوند؛ برای محاسبات گران‌قیمت و موازی‌سازی Keyهای مختلف، تفاوت آن را با Cache<TOutput,TKey> در نظر بگیر.

### 4.5. Convertors

- Namespace: Monsajem_Incs.Convertors
- کلاس: ConvertorFromTo
- برای ثبت Converterهای صریح بین نوع‌های .NET.
- RegisterConvertor<TFrom,TTo>(Func<TFrom,TTo>)
- value.Convert<TTo>()
- ConvertorFromTo.Convert<TFrom,TTo>(value)
- Overloadهایی مبتنی بر Type برای زمانی که نوع‌ها در Runtime مشخص می‌شوند.
- GetConvertor(fromType,toType) یک Delegate Cache‌شده برمی‌گرداند.
- Converter را در Startup ثبت کن، نه داخل مسیر پرتکرار درخواست.
- Registry از State استاتیک مشترک استفاده می‌کند؛ برای یک زوج نوع، Converterهای متعارض را از بخش‌های مستقل ثبت نکن.
- در نبود Converter، InvalidCastException رخ می‌دهد. تبدیل ورودی‌های نامعتبر را داخل Lambda مدیریت کن.

### 4.6. دیتابیس و Table abstraction

ریشهٔ API دیتابیس، Table<TValue,TKey> در Namespace زیر است:

Monsajem_Incs.Database.Base

شرط عمومی Key در Table:

where TKey : IComparable<TKey>

Table پایه را معمولاً مستقیماً نمی‌سازند؛ باید یکی از Providerها را انتخاب کرد. GetKey باید یک Key ثابت و پایدار برای هر رکورد برگرداند.

عملیات عمومی مهم:

| API | توضیح |
|---|---|
| Insert(value) | درج رکورد |
| GetItem(key) | دریافت ValueInfo؛ مقدار اصلی در .Value است |
| table[key] | دسترسی به همان اطلاعات رکورد از Indexer |
| GetPosition(key) | پیدا کردن موقعیت Key در Index مرتب |
| Update(key, action) | تغییر رکورد در مسیر به‌روزرسانی Table |
| Delete(key) | حذف رکورد از Table |
| GetItems(keys) | ساخت View از Keyهای انتخاب‌شده |
| GetElseItems(keys) | ساخت View مکمل |
| MakeKey(selector) | ساخت Key ثانویهٔ غیر یکتا |
| MakeUniqueKey(selector) | ساخت Key ثانویهٔ یکتا |
| UpdateOrInsert(...) | درج یا به‌روزرسانی بر اساس Key |

مثال الگوی CRUD:

~~~csharp
var products = new ArrayTable<Product, int>(
    product => product.Id,
    IsUpdateAble: true,
    Name: "Products");

products.Insert(new Product { Id = 101, Name = "Keyboard" });

Product item = products.GetItem(101).Value;

products.Update(101, current =>
{
    current.Name = "Mechanical Keyboard";
});

products.Delete(101);
~~~

Table دارای Events و SecurityEvents برای Hookهای چرخهٔ عمر و اعتبارسنجی است. برای Validation، Audit، Relation و هماهنگ‌سازی از مسیرهای رسمی Table استفاده کن. روی BasicActions، KeysInfo و آرایه‌های داخلی مستقیم تغییر نده.

#### Providerها

**ArrayTable<TValue,TKey>**

- Namespace: Monsajem_Incs.Database
- فقط حافظه‌ای است و برای Session، Test و Working Set مناسب است.
- سازنده: ArrayTable(getKey, IsUpdateAble, Name = null).
- از TreeBased Array و MemoryRegister استفاده می‌کند.
- با پایان Process دادهٔ ماندگار روی دیسک باقی نمی‌گذارد.

**DirectoryTable<TValue,TKey>**

- Namespace: Monsajem_Incs.Database.DirectoryTable
- ذخیرهٔ پایدار مبتنی بر فایل و StreamCollection.
- سازنده: DirectoryTable(directoryAddress, getKey, IsUpdateAble).
- Directory باید پیش از ساخت Table وجود داشته باشد؛ Provider در سازنده فایل Data را باز می‌کند.
- در سورس فعلی مسیر فایل با "\\" ساخته می‌شود؛ استفاده روی Linux/macOS نیازمند بازبینی یا اصلاح path handling است.
- TableName از نام پوشه گرفته می‌شود.
- از چند Instance مستقل برای نوشتن هم‌زمان روی یک Directory استفاده نکن مگر هماهنگی صریح ایجاد کرده باشی.

**KeyValue.DirBased.Table<TValue,TKey>**

- Namespace: Monsajem_Incs.Database.KeyValue.DirBased
- رکوردها جداگانه در مسیر V و Index در فایل K نگهداری می‌شوند.
- Key به شکل Serialize شده و Base64 برای نام فایل به‌کار می‌رود.
- کلاس Table در این Provider IDisposable است؛ Dispose را در پایان عمر استفاده انجام بده تا metadata ذخیره شود.
- در سورس فعلی pathها با Backslash ساخته می‌شوند.
- پیاده‌سازی FileDictionary متد Enumeration را کامل نکرده است؛ آن را Dictionary عمومی کامل فرض نکن.

**StreamTable<TValue,TKey>**

- Namespace: Monsajem_Incs.Database.Stream
- سازنده: StreamTable(tableName, stream, getKey, IsUpdateAble).
- Stream را فراخواننده می‌سازد و مالک آن باقی می‌ماند.
- Stream باید عملیات موردنیاز خواندن/نوشتن/Seek را پشتیبانی کند.
- هنگام ساخت، Index از رکوردهای Stream بازسازی می‌شود.
- برای Table روی فایل بازشده یا MemoryStream مناسب است، اما Transaction چندجدولی ندارد.

#### PartOfTable و Relation

PartOfTable<TValue,TKey> یک View از Keyهای انتخابی Table اصلی است؛ داده‌ها را Copy نمی‌کند و Storage مستقل ندارد.

- ساخت: table.GetItems(keys) یا table.GetElseItems(keys).
- عضویت: Accept(key) و Ignore(key).
- Accept رکورد را در Subset وارد می‌کند؛ Ignore آن را از Subset خارج می‌کند. هیچ‌کدام به معنی Delete از Table اصلی نیست.
- Parent Table باید در دسترس بماند.
- می‌تواند برای Filter، Relation و Sync جزئی به‌کار رود.

Relationها از طریق table.Relation<...>، فیلدهای PartOfTable/RelationItem و Join() متصل می‌شوند. هر دو سمت را بعد از ساخت Tableها و پیش از تغییر داده‌ها تعریف و Join کن. رفتار Insert، Update، تغییر Key، Delete، Accept/Ignore و Reload را تست کن.

#### Registerها

Namespaceها زیر Monsajem_Incs.Database.Register و Monsajem_Incs.Database.Register.Base قرار دارند.

Register<T> یک مقدار تایپ‌شده با چرخهٔ Load/Save است. Providerهای مستندشده شامل FileRegister<T>، MemoryRegister<T>، StreamRegister<T> و WebStorage-based هستند.

- Load(factory) در صورت شکست Load از Factory استفاده کرده و مقدار اولیه را Save می‌کند.
- برای FileRegister، پوشهٔ والد فایل باید قبلاً ساخته شده باشد.
- Register برای Settings و Metadata مناسب‌تر از Log append-only پرتکرار و حجیم است.

#### TableFinder و CDN

- TableFinder در Monsajem_Incs.Database.Base رجیستری Static و Process-level برای Tableهای نام‌گذاری‌شده است؛ Persistence مستقل ندارد و نام‌ها باید یکتا باشند.
- Providerهایی که TableName می‌گذارند خودشان ثبت می‌شوند؛ همان Table را دوباره دستی Register نکن.
- سمت سرور: CDNTable<TValue,TKey> در Monsajem_Incs.Database.CDN. پیش از ساخت CDNTable، DataRegister.Register را به Register پایدار وصل کن.
- سمت Client: Extensionهای GetUpdate در Monsajem_Incs.Database.Base؛ برای HTTP/CDN یا IndexedDB مبتنی بر WebAssembly.
- سمت Network: Extensionهای SendUpdate/GetUpdate روی IAsyncOprations و ISyncOprations.
- همگام‌سازی فقط برای Table با IsUpdateAble: true است. نام Table، Key selector، Key type و ترتیب عملیات در دو طرف باید یکسان باشند.

### 4.7. Serialization

Namespace مصرف عمومی:

Monsajem_Incs.Serialization

APIهای Extension:

- value.Serialize(...) → byte[]
- bytes.Deserialize<T>(...) → مقدار T
- bytes.Deserialize<T>(ref position, ...) → خواندن و پیش‌بردن Offset
- value.SizeOf<T>() و SizeOf<T>() → اندازهٔ ثابت شناخته‌شدهٔ Type، در صورت موجود بودن
- Callbackهای TrustToType و TrustToMethod برای بررسی مجوز Type/Method هنگام Resolve

مثال پایه:

~~~csharp
using Monsajem_Incs.Serialization;

public class Person
{
    public string Name;
    public int Age;
}

var person = new Person { Name = "Ada", Age = 36 };
byte[] bytes = person.Serialize();
Person restored = bytes.Deserialize<Person>();
~~~

نکات کاربردی:

- قرارداد سفارشی ISerializable<TData> برای کنترل دادهٔ میانی و روش بازسازی وجود دارد.
- برای داده‌های شبکه‌ای یا ورودی غیرقابل‌اعتماد، Callbackهای Trust و Validation نوع/محتوا را به‌کار ببر.
- از اجرای Delegateهای Deserialized یا فعال شدن Callbackهای سفارشی روی ورودی ناشناس جلوگیری کن.
- قالب داخلی Serialization را فرمت دائمی و قابل تبادل بین Runtimeهای متفاوت فرض نکن؛ برای Persistence چندنسخه‌ای یا Wire format مستقل، Versioning و Compatibility test لازم است.
- Typeهای Fixed-size از مسیر کپی خام حافظه استفاده می‌کنند؛ Layout و Endianness و Runtime در سازگاری اثر دارند.
- SizeOf == -1 به معنی نداشتن اندازهٔ ثابت شناخته‌شده در مسیر Metadata است؛ آن را با sizeof زبان یکی ندان.

فایل‌های داخل Serialization/Serialization موتور داخلی‌اند؛ مصرف معمول برنامه باید از Extensionهای عمومی استفاده کند. در توسعهٔ برنامهٔ جدید به آن پوشه وابسته نشو مگر نیاز خاصی به توسعهٔ موتور Serializer وجود داشته باشد.

**محدودیت‌های کد فعلی که هنگام مصرف باید لحاظ شوند:**

1. در _Base.cs مسیر Deserialize برای Typeهای ConstantSize، BytesToStruct<T>(Data, 0) را برمی‌گرداند؛ در نتیجه Overload دارای ref position در این مسیر Offset ورودی را لحاظ نمی‌کند. برای خواندن چند مقدار Fixed-size متوالی با Offset، فعلاً به این رفتار تکیه نکن.
2. در مسیر خواندن String، Offset باید بر اساس تعداد بایت UTF-8 پیش برود. پیاده‌سازی فعلی در Read_Write.cs از طول string دیکدشده برای افزایش Offset استفاده می‌کند؛ برای متن Unicode، مخصوصاً متن چندبایتی، امکان به‌هم‌ریختگی Offset وجود دارد.
3. مسیرهای خام Fixed-size برای انتقال قابل‌حمل میان Platform/Runtimeهای متفاوت طراحی‌شده تلقی نشوند.
4. بررسی ایستای قبلی روی Serialization، مشکلات دیگری از جمله ناسازگاری احتمالی مسیر DateTime، رفتار IWhenCanSerialize، اختلاف قالب Debug/Release، Cache و Thread-safety را نیز نشان داده است. قبل از استفاده در مسیر حیاتی، Typeهای دقیق برنامه را Round-trip و Fuzz/Boundary test کن.

---

## 5. شبکه و پروتکل داده

بخش Network زیر BasicFrameWorks/Network قرار دارد. لایه‌ها از هم جدا شده‌اند:

- Transport: ارسال و دریافت Byte.
- Socket: مدیریت اتصال و Packet framing.
- NetworkService: عملیات Typed و ترتیب درخواست/پاسخ.
- Provider: TCP، WebSocket، Virtual و WebService adapter.

### 5.1. NetworkService و IAsyncOprations

Namespace:

Monsajem_Incs.Net.Base.Service

Interface اصلی:

IAsyncOprations

نام Interface در سورس دقیقاً Oprations نوشته شده است؛ آن را به Operations اصلاح نکن.

عملیات مهم:

- SendData<T>(value) و GetData<T>()
- SendArray<T>(items) و GetArray<T>()
- RunOnOtherSide(...) برای ارسال درخواست اجرای Delegate روی Peer
- RunRecivedAction(...) برای دریافت و Dispatch درخواست اجرای Delegate
- Sync(...) برای هماهنگی وضعیت موفقیت/خطا در دو سمت
- Stop() برای خاتمهٔ Session

هر دو طرف باید دقیقاً روی ترتیب Send/Get و نوع داده توافق داشته باشند. SendArray ابتدا تعداد عناصر را ارسال می‌کند و بعد عناصر را یکی‌یکی می‌فرستد.

~~~csharp
using Monsajem_Incs.Net.Tcp;
using System.Net;
using System.Threading.Tasks;

var client = new Client();

await client.Connect(
    new IPEndPoint(IPAddress.Loopback, 5050),
    async operations =>
    {
        await operations.SendData("get-status");
        string status = await operations.GetData<string>();
    });
~~~

Client.Connect عملیات را داخل Callback اجرا می‌کند و پس از پایان Callback، Operation wrapper و Socket را می‌بندد. کار لازم برای همان Session باید داخل Callback کامل شود.

برای Socket متصل‌شدهٔ موجود می‌توان AsyncOprations<TAddress> را از Namespace Monsajem_Incs.Net.Base.Service مستقیماً ساخت.

SyncOprations Wrapper همگام دارد؛ در UI و برنامه‌های Async از API غیرهمگام و await استفاده کن.

### 5.2. TCP و Socket

Namespaceهای اصلی:

- Monsajem_Incs.Net.Tcp
- Monsajem_Incs.Net.Tcp.Socket
- Monsajem_Incs.Net.Base.Socket

انواع مهم:

- Client سطح‌بالا برای اتصال TCP همراه NetworkService.
- TcpClientSocket
- TcpServerSocket
- ClientSocket<TAddress>
- ServerSocket<TAddress>
- IClientSocket

در TCP، هر Send الزاماً به یک Receive متناظر تبدیل نمی‌شود؛ TCP Byte stream است نه Message protocol. برای Packet framing از SendPacket و RecivePacket استفاده کن؛ Packet دارای Prefix طول 4-byte است.

نام‌های متد در سورس شامل املای زیر است:

- Recive
- RecivePacket
- Disconncet

این املا را در فراخوانی فعلی API عیناً رعایت کن.

برای Transport جدید، از ClientSocket<TAddress> مشتق شو و Hookهای Inner_Connect، Inner_Disconnect و Inner_Send را پیاده‌سازی کن؛ Buffering و Framing مشترک در Base انجام می‌شود.

### 5.3. امنیت ارتباط

RunOnOtherSide اطلاعات Delegate را Serialize می‌کند و در طرف مقابل می‌تواند منجر به اجرای کد شود. این API برای Peer کاملاً مورداعتماد است و جایگزین پروتکل Command محدود و Allowlistشده نیست.

- آن را به Client ناشناس یا اینترنت عمومی نده.
- در دریافت Remote Delegate، Permission callback را بررسی و محدود کن.
- Peer را احراز هویت و مجوزدهی کن.
- Payload، اندازهٔ Packet و نوع پیام را Validate کن.
- TCP Socket معمولی به‌خودی‌خود TLS/Auth ندارد.
- از یک Socket برای چند مکالمهٔ مستقل موازی بدون هماهنگی ترتیب عملیات استفاده نکن.

### 5.4. دیگر Transportها

- Network/Virtual: Transport درون‌فرآیندی برای تست و ترکیب پروتکل‌ها؛ شبکهٔ واقعی یا مرز امنیتی نیست.
- Network/WebSocket: Wrapperهای clsCL و clsSV روی WebSocket؛ برای API دقیق سورس همان دو فایل را ببین.
- WASM/WebService: WebSocket Client مبتنی بر ClientWebSocket که NetworkService Typed protocol را حمل می‌کند؛ این یک JSON WebSocket عمومی نیست.
- Network/WebService: Adapterها؛ برای پیاده‌سازی دقیق باید سورس و Runtime مورد نیاز را بررسی کرد.
- پوشهٔ websocket-sharp در فایل پروژه از Compile حذف شده است؛ صرف حضور سورس آن به معنی فعال بودن آن در Assembly اصلی نیست.

**محدودیت WebAssembly WebService فعلی:** URI با ws:// ساخته می‌شود، نه wss://؛ CancellationToken نیز از API این Helper در اختیار فراخواننده نیست. برای دادهٔ خصوصی تا تعیین/اصلاح امنیت Transport به آن تکیه نکن.

---

## 6. HttpService و تولید JavaScript از C#

### HttpService

Namespace:

Monsajem_Incs.HttpService

انواع مهم: Service، Responsor و Request.

~~~csharp
using Monsajem_Incs.HttpService;

var service = new Service(
    "http://localhost:8080/",
    () => Request.Response("Hello"));

service.AddService("health", () =>
{
    Request.Response("ok");
});

service.Start();
~~~

- Routeها با AddService ساخته می‌شوند و امکان Route تو در تو وجود دارد.
- Request.Response می‌تواند String، Byte[] یا Stream برگرداند.
- Request از Thread-static context برای Request جاری استفاده می‌کند؛ آن را بیرون از اجرای Route یا Thread مربوطه صدا نزن.
- با Stop() Listener را متوقف کن.
- این ماژول یک HTTP Listener ساده است؛ جایگزین کامل ASP.NET Core با Middleware، Auth، Request limits، Cancellation و Routing production-grade نیست.

**هشدار جدی:** سازندهٔ Service مسیرهای داخلی مثل Action و ActionWithJDData و ActionWithJMData را ثبت می‌کند که Delegate دریافت‌شده را Deserialize و Invoke می‌کنند. این Endpointها می‌توانند به اجرای کد منجر شوند. برای اینترنت عمومی یا Client ناشناس مناسب نیستند؛ قبل از استفاده، احراز هویت، مجوز، محدودیت دسترسی و طراحی جایگزین امن لازم است.

### JavaScript integration

Namespace:

Monsajem_Incs.HttpService.JavaScript

کلاس/شیء عمومی js، Wrapperهای Declare، Document، HtmlElement، Ajax، Storage، Style و ReturnAble را فراهم می‌کند.

این Wrapperها JavaScript را به شکل Script تولید می‌کنند؛ در .NET اجرا نمی‌شوند. نوع‌های سمت JavaScript مثل String_js، Number_js، Bool_js، Array_js<T>، Ref_js و Runable_js برای ساخت Expression استفاده می‌شوند.

- وقتی محاسبه باید در سرور انجام شود، نوع C# واقعی استفاده کن.
- وقتی Expression باید در Browser اجرا شود، Wrapperهای *_js را به‌کار ببر.
- از Eval و الحاق Stringهای ورودی کاربر به Source جاوااسکریپت دوری کن.
- js.RunAtServer از مسیر Delegate serialization استفاده می‌کند و همان هشدار امنیتی Remote execution را دارد.

---

## 7. DynamicAssembly و Runtime code generation

Namespace:

Monsajem_Incs.DynamicAssembly

این بخش برای Reflection، DynamicMethod، Reflection.Emit، ساخت Type و دسترسی سریع‌تر به Fieldهاست.

### DynamicMethodBuilder

برای ساخت DynamicMethod و Delegate تایپ‌شده:

~~~csharp
using Monsajem_Incs.DynamicAssembly;
using System;
using System.Reflection.Emit;

Func<int, int> addOne = DynamicMethodBuilder.Delegate<Func<int, int>>(
    "AddOne",
    il =>
    {
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Add);
        il.Emit(OpCodes.Ret);
    });

int result = addOne(41);
~~~

IL باید با Signature Delegate و قوانین evaluation stack سازگار باشد.

### TypeController و FieldControler

- TypeController<T> برای دریافت Field/Methodهای Type از جمله بخشی از وراثت.
- FieldControler یک FieldInfo را به Getter/Setter Delegate تبدیل می‌کند.
- FieldControler<ParentType,FieldType> نوع Generic با Getter/Setter تایپ‌شده و امکان گرفتن ref FieldType است.
- FieldControler.GetFields می‌تواند Fieldهای عمومی/خصوصی و فیلدهای Private کلاس‌های پایه را جمع‌آوری کند؛ BindingFlags و Filter را دقیق انتخاب کن.

### TypeBuilder

TypeBuilder Wrapper روی Reflection.Emit است؛ می‌تواند Assembly و Type ایجاد کند و Field، Method و Property تعریف کند. نوع ساخته‌شده Runtime metadata است و خودبه‌خود به C# یا DLL پایدار تبدیل نمی‌شود.

### AssemblyReader و ClassHelpers

- AseemblyReader برای خواندن IL و MethodBody اسمبلی‌های Load شده است؛ IL کد منبع C# نیست.
- ClassHelpers شامل AutoRunAttribute و Extension AutoRuns() است؛ متدهای علامت‌گذاری‌شده را با Reflection Invoke می‌کند. متدهای AutoRun باید بدون آرگومان قابل فراخوانی باشند.

**محدودیت Runtime code generation:** Reflection.Emit و DynamicMethod ممکن است در محیط‌های AOT/Trimming یا Runtimeهای محدود قابل استفاده نباشند. Delegateهای ساخته‌شده را Cache کن؛ در مسیر پرتکرار بارها Type/IL تولید نکن.

---

## 8. ابزارهای عمومی و هماهنگی

### SafeAccess

Namespace:

Monsajem_Incs.Async

- Locker<T>: دسترسی Lock‌شده به مقدار؛ Lock() یک IDisposable برمی‌گرداند و الگوی مناسب آن using است.
- LockedValue: Getter/Setter با Lock مستقل.
- WaitForChange(): انتظار برای رویداد تغییر بعدی.
- AsyncTaskQueue: اجرای عملیات Async به ترتیب در یک صف واحد.
- Task_EX: Helperهایی از جمله CheckAll، CheckAny، StartWaitAsQueue، StartWait با Limit و TimeOut.

نکات:
- بخش بحرانی Lock را کوتاه نگه دار و در زمان Hold کردن Lock عملیات I/O یا await انجام نده.
- AsyncTaskQueue صف سریالی است، نه Worker pool موازی.
- API صف CancellationToken ندارد؛ لغو کار را در سطح Application طراحی کن.

### Patterns

Namespace:

Monsajem_Incs.Pattern

Function<T> و BrowsedFunction<T> برای Scanner/Parser ترکیبی هستند.

- سازنده می‌تواند Predicate در موقعیت آرایه بگیرد.
- AddSub Recognizer فرزند اضافه می‌کند.
- Browse(input) درخت نتیجه می‌سازد.
- Compile مقادیر تشخیص‌داده‌شده را دوباره به Array تبدیل می‌کند.
- این ماژول Parser/Lexer کامل با Error recovery و گزارش خطا نیست؛ برای ورودی غیرقابل‌اعتماد Validation جداگانه لازم است.

### States

نوع: States.State

برای دنبالهٔ لینک‌شدهٔ Stateها با Next، Back، Replace، Route و Focuse() است. UI، Persistence یا Resource management به‌صورت خودکار انجام نمی‌دهد. Back و Replace فرض می‌کنند State قبلی موجود است.

### Tester و Timing

Namespace:

Monsajem_Incs.TimeingTester

- Timing.run(Action, name) و نسخهٔ Async برای زمان‌سنجی ساده.
- Timing.GetInfos() مجموع زمان، میانگین و تعداد اجرا را نمایش می‌دهد.
- اطلاعات زمان‌سنجی Static و سراسری‌اند و Reset عمومی در کلاس فعلی دیده نمی‌شود.
- StreamLoger Delegate را Serialize و وضعیت پایان اجرا را روی Stream ثبت می‌کند؛ لاگ‌های آن Executable data هستند. فقط لاگ مورداعتماد را Deserialize/Invoke کن.
- برای ادعای Performance از Benchmark قابل تکرار استفاده کن؛ Timing ابزار Benchmark دقیق نیست.

### Calculator

Namespace:

Monsajem_Incs.Calculator

DirectCalculator<Result,Input> برای Lookup table با نوع‌های unmanaged است. CalcPos شاخص دادهٔ ورودی در جدول نتیجه را تعیین می‌کند و Calc آرایهٔ نتیجه می‌سازد.

README فعلی یک ایراد احتمالی در حساب pointer index گزارش می‌کند: استفاده از Byte size در جاهایی که Pointer به index عنصر نیاز دارد. آن را برای Batch یا نوع‌هایی با اندازهٔ متفاوت بدون تست و بازبینی استفاده نکن.

### Common

- ValueHolder<T> در Namespace Monsajem_Incs: Wrapper قابل‌تغییر با Value، HaveValue و Conversion ضمنی به/از T.
- HaveValue فقط نشان می‌دهد Value از مسیر Set مقداردهی شده؛ Conversion به T به‌خودی‌خود مقداردهی نشده را رد نمی‌کند.
- Operatorهای محاسباتی ValueHolder از dynamic استفاده می‌کنند؛ کارایی آن‌ها را با محاسبهٔ مستقیم T برابر فرض نکن.
- OneOfTypes<T1,T2> در سورس فعلی یک کلاس خالی است و Union واقعی با Discriminator یا Value access ندارد؛ برای انتخاب بین دو نوع از آن استفاده نکن.

---

## 9. WebAssembly و Browser APIها

ریشه:

Monsajem_incs/WASM

این بخش برای محیط Browser/WebAssembly است، نه برنامهٔ عادی Console یا Server.

### 9.1. راه‌اندازی JS Bridge

Namespace:

WebAssembly.Browser.MonsajemDomHelpers

ورودی اصلی: کلاس استاتیک js.

ابتدا Runtime واقعی از Host را دریافت و Bridge را Initialize کن:

~~~csharp
using Microsoft.JSInterop;
using WebAssembly.Browser.MonsajemDomHelpers;

public static class BrowserBridge
{
    public static void Initialize(JSInProcessRuntime runtime)
    {
        js.Start(runtime);
    }
}
~~~

قبل از اجرای js.Document یا DOM wrapperها، js.Start باید اجرا شده باشد.

### 9.2. Browser DOM

Namespace:

WebAssembly.Browser.DOM

Wrapperهای C# برای Document، Window، Node، Element، HTML elementها، Eventها، Browser Storage و File API دارد.

- DOM objectها نمای Live از Objectهای JavaScript هستند، نه کپی مستقل C#.
- GetElementById<T> و CreateElement<T> برای کار با Elementهای تایپ‌شده استفاده می‌شوند.
- Eventهای Click، Keyboard، Mouse، Pointer، Drag، Clipboard، Focus و غیره Wrapper دارند.
- برای جلوگیری از رفتار پیش‌فرض، در Event مناسب PreventDefault() را فقط در صورت Cancelable بودن اجرا کن.
- فایل‌های انتخابی کاربر با FileReader قابل خواندن‌اند؛ این مجوز دسترسی آزاد به Filesystem کاربر نیست.

### 9.3. WASM Client

Namespace:

Monsajem_Incs.WasmClient

برای اتصال Client به NetworkService سرور است:

~~~csharp
using Monsajem_Incs.WasmClient;

Network.Service_IpAddress = "127.0.0.1";
Network.Service_Port = 5050;

await Network.Connect(async operations =>
{
    await operations.SendData("get-version");
    string version = await operations.GetData<string>();
});
~~~

در پیاده‌سازی فعلی، مقصد اتصال از Static fieldهای Service_IpAddress و Service_Port استفاده می‌کند؛ پارامترهای Ip و Port در Overload فعلی مقصد را انتخاب نمی‌کنند. پیش از اتصال Static fieldها را مقداردهی کن.

این Client از همان Typed NetworkService protocol استفاده می‌کند و ترتیب عملیات Client و Server باید یکسان باشد. اطلاعات محرمانه یا Secret را داخل WASM client قرار نده؛ فایل و حافظهٔ مرورگر برای کاربر قابل مشاهده است.

### 9.4. Monsajem Views

Namespaceهای اصلی:

- Monsajem_Incs.Views
- Monsajem_Incs.Views.Maker.ValueTypes
- Monsajem_Incs.Views.Maker.Database
- Monsajem_Incs.Views.Shower.Database

#### Page

از Page ارث‌بری کن، Address یکتا بده و Ready() را برای ساخت محتوا پیاده‌سازی کن:

~~~csharp
using Monsajem_Incs.Views;
using WebAssembly.Browser.DOM;
using WebAssembly.Browser.MonsajemDomHelpers;
using System.Threading.Tasks;

public sealed class AboutPage : Page
{
    public override string Address => "About";

    protected override Task Ready()
    {
        var heading = js.Document.CreateElement<HTMLHeadingElement>();
        heading.TextContent = "About";
        MainElement.AppendChild(heading);
        return Task.CompletedTask;
    }
}
~~~

بعد از آماده شدن Main Element و Bridge، Pageها را با Page.SubmitPage(mainElement, pages...) ثبت کن و با Show() نمایش بده.

Page.HaveData امکان پارامتر رشته‌ای یا دادهٔ Serialize شده در URL را فراهم می‌کند. URL را کانال امن تلقی نکن. دادهٔ URL ممکن است در History و Log ثبت شود؛ Secret یا دادهٔ بزرگ در آن قرار نده. Overload Show(int) در کد فعلی Recursive است؛ از آن استفاده نکن و Overload عمومی/رشته‌ای یا Generic را بررسی کن.

#### Maker و Database Views

با RegisterView، View و Edit view برای Table ثبت می‌شود. Field nameهای View باید با Field nameهای Data type یکسان باشند و View type باید Public parameterless constructor و فیلد Main داشته باشد.

- Show View معمولاً Fieldهای مشابه داده را به TextContent می‌ریزد.
- Edit View از Inputهایی با نام منطبق و یک Done button استفاده می‌کند.
- Typeهای سفارشی برای تبدیل باید در Convertors قابل تبدیل باشند.
- Extensionهای مهم: MakeShowView، MakeEditView، MakeInsertView و SyncUpdate.
- در Shower: ShowItems، ShowInsert، ShowUpdate و ProvideUri.

Maker از Reflection و Field name mapping استفاده می‌کند؛ هر تغییر نام در Model و View باید با هم هماهنگ شود. این لایه Validation دامنه را به‌جای Application انجام نمی‌دهد.

#### Browser DataBase

TableMaker نقطهٔ Extension برای ایجاد Table در Browser است؛ پیاده‌سازی عمومی Storage provider برای همهٔ نیازها در این پوشه وجود ندارد. برنامه باید Provider مشخص خود را تعریف کند و رفتار persistence، key index و recovery را تعیین کند.

### 9.5. Resources

مسیر دقیق پوشه در مخزن WASM/Resorces (با همین املای Resorces) است.

- Monsajem.tt ساختار پوشهٔ Resorces/ را می‌خواند.
- خروجی C# در Monsajem.cs با Namespace Monsajem_Incs.Resources تولید می‌شود.
- HTML/CSS/JS resourceها به Wrapperهای Strongly-typed تبدیل می‌شوند؛ برای نمونه Base.Html.button_html.
- در صورت افزودن/تغییر فایل Resource، فایل منبع را ویرایش و Generator را دوباره اجرا کن؛ Monsajem.cs خروجی تولیدشده است و نباید دستی ویرایش شود.
- Resourceهای HTML فقط Markup و IDهای مورد نیاز را فراهم می‌کنند؛ منطق Event، Validation، Data access و Authorization بر عهده برنامه است.
- IDهای مورد استفاده در کد C# را در زمان تغییر Template ثابت نگه دار یا تمام ارجاع‌ها را هم‌زمان تغییر بده.

---

## 10. الگوی انتخاب درست اجزا

برای جلوگیری از ساخت دوبارهٔ قابلیت موجود، پیش از پیاده‌سازی این پرسش‌ها را پاسخ بده:

### اگر مسئله دربارهٔ مجموعه/آرایه است
- آیا داده باید مرتب بماند؟
- آیا درج/حذف وسط زیاد است؟ TreeBased.Array<T>.
- آیا Append و Indexer سریع مهم‌تر از درج وسط است؟ DynamicSize.Array<T>.
- آیا ظرفیت ثابت است؟ FixedSize.Array<T>.
- آیا دنباله خیلی بزرگ و قطعه‌بندی مطلوب است؟ Hyper.ArrayHuge<T>.
- آیا فقط View روی ورودی لازم است؟ IPointerArray<T>.
- آیا داده باید روی Stream قرار بگیرد؟ StreamCollection<T>.

### اگر مسئله دربارهٔ Key/Value یا Database است
- آیا فقط Dictionary مرتب کافی است یا Table با ValueInfo، Update code و Event لازم است؟
- داده فقط تا پایان Process لازم است؟ ArrayTable.
- داده باید در فایل پایدار شود؟ DirectoryTable یا KeyValue.DirBased.Table.
- Stream از قبل در اختیار برنامه است؟ StreamTable.
- فقط زیرمجموعه‌ای از رکوردها باید دیده/همگام شود؟ PartOfTable.
- همگام‌سازی تغییرات لازم است؟ Table باید Updateable باشد؛ سپس Network یا CDN provider مناسب انتخاب شود.

### اگر مسئله دربارهٔ سرعت است
- نخست مشخص کن گلوگاه Allocation، Boxing، الگوریتم، I/O، Serialization، Lock یا Network است.
- از نوع و ساختار مناسب موجود استفاده کن؛ نام Fast یا Huge به‌تنهایی معیار نیست.
- Benchmark با ورودی، تعداد رکورد و الگوی دسترسی واقعی انجام بده.
- Timing را معیار نهایی ادعای سرعت فرض نکن.
- تنظیم Optimize=false در پروژهٔ فعلی را در مقایسه‌های Release لحاظ کن.

### اگر مسئله دربارهٔ ارتباط است
- برای انتقال Typed از NetworkService استفاده کن.
- برای Byte stream خام از Socket استفاده کن و Framing را صریحاً تعریف کن.
- برای WebSocket عمومی، فرض نکن پروتکل Monsajem با JSON یا WebSocket دلخواه سازگار است.
- برای شبکهٔ غیرقابل‌اعتماد Remote Delegate را کنار بگذار و پروتکل Command صریح طراحی کن.

## 11. محدودیت‌های مهم و وضعیت قابلیت‌ها

این فهرست برای جلوگیری از انتخاب اشتباه در پروژهٔ جدید است. وضعیت‌ها از READMEها و مرور ایستای سورس همین نسخه جمع‌آوری شده‌اند؛ پیش از استفاده، دوباره با سورس فعلی تطبیق بده.

| بخش | وضعیت/احتیاط |
|---|---|
| Common.OneOfTypes<T1,T2> | کلاس خالی؛ Union قابل مصرف نیست |
| Array.StreamBased.Array<T> | سورس Comment شده و پیاده‌سازی فعال ندارد |
| IPointerArray<T>.operator + | در README ایراد طول View خروجی گزارش شده |
| Byte StreamCollection | DeleteFrom و MakeSameNew پیاده‌سازی کامل ندارند |
| Collection.Dictionary | Non-generic Enumerator و Clear ناقص‌اند |
| CacheHardDrive.cs | نام فایل با رفتار واقعی تطابق ندارد؛ Cache فعلی Memory است |
| Batch Cache | ممکن است ترتیب خروجی بر اساس Key مرتب‌شده باشد، نه ورودی اولیه |
| DirectCalculator | ایراد احتمالی در Offset محاسبهٔ Pointer؛ برای Batch تست شود |
| DirectoryTable و DirBased | ساخت مسیر با Backslash؛ برای OSهای غیر Windows بازبینی شود |
| WebStorage StorageDictionary | بعضی Enumeration و positional APIها ناقص‌اند |
| HttpService | Routeهای داخلی Delegate execution حساس و فاقد لایهٔ کامل Auth هستند |
| Network Remote Delegate | امکان اجرای کد سمت Peer؛ فقط برای Peer مجاز |
| WASM WebService | در سورس فعلی ws://، نه wss:// |
| WASM Client Network | مقصد از Static field استفاده می‌کند؛ بعضی پارامترهای Overload نادیده گرفته می‌شوند |
| Page.HaveData.Show(int) | Recursive در پیاده‌سازی فعلی؛ از آن استفاده نشود |
| Calculator.DirectCalculator | نیازمند تست اندازه‌های ورودی/خروجی و Batch |
| Serializer ثابت | مسیر ConstantSize از کپی خام حافظه استفاده می‌کند؛ قابلیت حمل باینری تضمین نیست |
| Serializer Offset | Deserialize ثابت در سورس فعلی Offset را به صفر می‌برد |
| Serializer String | Offset رشتهٔ چندبایتی UTF-8 نیازمند اصلاح/تست است |
| websocket-sharp | از Compile پروژهٔ اصلی حذف شده |
| WebService_Sharp.cs | از Compile پروژهٔ اصلی حذف شده |
| Optimize Release | مقدار Optimize در csproj فعلی False است |

«ناقص» به معنی بی‌ارزش بودن تمام ماژول نیست؛ یعنی فقط عضو/رفتار علامت‌گذاری‌شده را نباید بدون بررسی فرض کرد.

## 12. روش پیشنهادی ساخت پروژهٔ جدید با این کتابخانه

1. نیاز را به قابلیت‌های کوچک تقسیم کن: Storage، Collection، Conversion، Serialization، Network، UI و غیره.
2. برای هر قابلیت، نزدیک‌ترین ماژول را از جدول بخش 3 انتخاب کن.
3. README همان ماژول را باز کن.
4. Namespace و Signature را از سورس تأیید کن.
5. یک نمونهٔ کوچک قابل Build از همان API بساز.
6. اگر رفتار درست بود، آن جزء را در معماری پروژهٔ جدید مصرف کن.
7. فقط برای نیازهایی که پوشش داده نشده‌اند، کد جدید بنویس.
8. اگر قابلیت موجود ناقص است، ابتدا مشخص کن آیا می‌توان از مسیر جایگزین موجود استفاده کرد؛ اگر نه، محدودیت را واضح بگو و اصلاح/جایگزین را از مصرف‌کننده جدا کن.
9. برای دادهٔ پایدار یا شبکه، Versioning، Validation، Recovery و Security را در طراحی پروژهٔ جدید اضافه کن؛ صرف استفاده از API کتابخانه به معنی فراهم بودن همهٔ این تضمین‌ها نیست.

## 13. فایل‌های راهنمای تخصصی

لینک‌های زیر از ریشهٔ مخزن نسبی‌اند. برای یک کار مشخص، فقط راهنمای همان ماژول و در صورت نیاز README زیرشاخه را باز کن.

### ریشه و BasicFrameWorks

- [Monsajem_incs overview](Monsajem_incs/README.md)
- [BasicFrameWorks overview](Monsajem_incs/BasicFrameWorks/README.md)
- [Common](Monsajem_incs/BasicFrameWorks/Common/README.md)
- [OneOfTypes](Monsajem_incs/BasicFrameWorks/Common/OneOfTypes/README.md)
- [Calculator](Monsajem_incs/BasicFrameWorks/Calculator/README.md)
- [DynamicAssembly](Monsajem_incs/BasicFrameWorks/DynamicAssembly/README.md)
- [DynamicAssembly / TypeBuilder](Monsajem_incs/BasicFrameWorks/DynamicAssembly/TypeBuilder/README.md)
- [DynamicAssembly / ClassHelpers](Monsajem_incs/BasicFrameWorks/DynamicAssembly/ClassHelpers/README.md)
- [DynamicAssembly / AssemblyReader](Monsajem_incs/BasicFrameWorks/DynamicAssembly/AseemblyReader/README.md)
- [HttpService](Monsajem_incs/BasicFrameWorks/HttpService/README.md)
- [HttpService / JavaScript](Monsajem_incs/BasicFrameWorks/HttpService/JavaScript/README.md)
- [HttpService / ReturnAble](Monsajem_incs/BasicFrameWorks/HttpService/JavaScript/ReturnAble/README.md)
- [HttpService / Style](Monsajem_incs/BasicFrameWorks/HttpService/JavaScript/Style/README.md)
- [HttpService / Html](Monsajem_incs/BasicFrameWorks/HttpService/Html/README.md)
- [Patterns](Monsajem_incs/BasicFrameWorks/Patterns/README.md)
- [SafeAccess](Monsajem_incs/BasicFrameWorks/SafeAccess/README.md)
- [States](Monsajem_incs/BasicFrameWorks/States/README.md)
- [Tester](Monsajem_incs/BasicFrameWorks/Tester/README.md)

### Datawork / Array و Collections

- [Datawork overview](Monsajem_incs/BasicFrameWorks/Datawork/README.md)
- [Array overview](Monsajem_incs/BasicFrameWorks/Datawork/Array/Readme.md)
- [Array variants](Monsajem_incs/BasicFrameWorks/Datawork/Array/Array/README.md)
- [DynamicSize Array](Monsajem_incs/BasicFrameWorks/Datawork/Array/Array/DynamicSize/Readme.md)
- [FixedSize Array](Monsajem_incs/BasicFrameWorks/Datawork/Array/Array/FixedSize/README.md)
- [Huge Array](Monsajem_incs/BasicFrameWorks/Datawork/Array/Array/Huge/Readme.md)
- [TreeBased Array](Monsajem_incs/BasicFrameWorks/Datawork/Array/Tree/Readme.md)
- [Array base / IPointerArray](Monsajem_incs/BasicFrameWorks/Datawork/Array/_Base/README.md)
- [Array extensions](Monsajem_incs/BasicFrameWorks/Datawork/Array/Extentions/README.md)
- [Dictionary](Monsajem_incs/BasicFrameWorks/Datawork/Dictionary/README.md)
- [Cache](Monsajem_incs/BasicFrameWorks/Datawork/Cache/README.md)
- [Convertors](Monsajem_incs/BasicFrameWorks/Datawork/Convertors/Readme.md)
- [Stream overview](Monsajem_incs/BasicFrameWorks/Datawork/Stream/README.md)
- [StreamController](Monsajem_incs/BasicFrameWorks/Datawork/Stream/Controller/README.md)
- [Stream byte collection](Monsajem_incs/BasicFrameWorks/Datawork/Stream/StreamBytesCollection/README.md)
- [StreamCollection<T>](Monsajem_incs/BasicFrameWorks/Datawork/Stream/StreamCollection/README.md)
- [StreamDictionary](Monsajem_incs/BasicFrameWorks/Datawork/Stream/StreamDictionary/README.md)
- [StreamDB](Monsajem_incs/BasicFrameWorks/Datawork/StreamDB/README.md)

### Datawork / Database و Serialization

- [Database overview](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/README.md)
- [Database interface](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/DatabaseInterface/Readme.md)
- [KeyValueDatabase API](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/DatabaseInterface/KeyValueDatabase/README.md)
- [PartOfTable](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/DatabaseInterface/PartOfTable/README.md)
- [Relations](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/DatabaseInterface/KeyValueDatabase/Relation/README.md)
- [TableFinder](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/DatabaseInterface/KeyValueDatabase/RuntimeInfo/README.md)
- [Network database synchronization](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/DatabaseInterface/KeyValueDatabase/Network/README.md)
- [CDN client synchronization](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/DatabaseInterface/KeyValueDatabase/CDN/Readme.md)
- [DirectoryTable](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/FileDatabase/README.md)
- [KeyValueDB](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/KeyValueDB/README.md)
- [StreamTable](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/StreamDB/README.md)
- [Registers](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/Register/README.md)
- [CDN server](Monsajem_incs/BasicFrameWorks/Datawork/DataBase/CDN/Readme.md)
- [Serialization public API](Monsajem_incs/BasicFrameWorks/Datawork/Serialization/Readme.md)
- [Serialization engine folder](Monsajem_incs/BasicFrameWorks/Datawork/Serialization/Serialization/README.md)

### Network

- [Network overview](Monsajem_incs/BasicFrameWorks/Network/README.md)
- [NetworkService](Monsajem_incs/BasicFrameWorks/Network/NetworkService/Readme.md)
- [NetworkService operations](Monsajem_incs/BasicFrameWorks/Network/NetworkService/Service/Readme.md)
- [NetworkService Socket](Monsajem_incs/BasicFrameWorks/Network/NetworkService/Socket/Readme.md)
- [TCP](Monsajem_incs/BasicFrameWorks/Network/TcpService/README.md)
- [Virtual transport](Monsajem_incs/BasicFrameWorks/Network/Virtual/README.md)
- [WebSocket wrappers](Monsajem_incs/BasicFrameWorks/Network/WebSocket/README.md)
- [WebService adapters](Monsajem_incs/BasicFrameWorks/Network/WebService/README.md)

### WASM / Browser / Views

- [WASM overview](Monsajem_incs/WASM/README.md)
- [Browser overview](Monsajem_incs/WASM/Browser/README.md)
- [Browser DOM](Monsajem_incs/WASM/Browser/DOM/README.md)
- [Browser DOM Enums](Monsajem_incs/WASM/Browser/DOM/Enums/README.md)
- [Browser DOM Events](Monsajem_incs/WASM/Browser/DOM/Events/README.md)
- [Browser File API](Monsajem_incs/WASM/Browser/DOM/File/README.md)
- [Client](Monsajem_incs/WASM/Client/README.md)
- [Client Database extension](Monsajem_incs/WASM/Client/DataBase/README.md)
- [Client UserControler](Monsajem_incs/WASM/Client/UserControler/README.md)
- [Monsajem DOM Helpers](Monsajem_incs/WASM/MonsajemDomHelpers/README.md)
- [Monsajem Views](Monsajem_incs/WASM/Monsajem_Views/README.md)
- [Page/Menu primitives](Monsajem_incs/WASM/Monsajem_Views/MyClass/README.md)
- [View Maker](Monsajem_incs/WASM/Monsajem_Views/MyClass/Maker/README.md)
- [Database View Maker](Monsajem_incs/WASM/Monsajem_Views/MyClass/Maker/Databases/README.md)
- [Value Type View Maker](Monsajem_incs/WASM/Monsajem_Views/MyClass/Maker/ValueTypes/README.md)
- [View Shower](Monsajem_incs/WASM/Monsajem_Views/MyClass/Shower/README.md)
- [View helper elements](Monsajem_incs/WASM/Monsajem_Views/MyClass/Helpers_Elements/README.md)
- [WASM WebService](Monsajem_incs/WASM/WebService/README.md)
- [Resource generation](Monsajem_incs/WASM/Resorces/README.md)
- [Resource tree](Monsajem_incs/WASM/Resorces/Resorces/README.md)
- [Base UI resources](Monsajem_incs/WASM/Resorces/Resorces/Base/README.md)
- [HTML templates](Monsajem_incs/WASM/Resorces/Resorces/Base/Html/README.md)
- [Chat templates](Monsajem_incs/WASM/Resorces/Resorces/Base/Chat/README.md)
- [Partial templates](Monsajem_incs/WASM/Resorces/Resorces/Base/Partials/README.md)
- [Edit partial templates](Monsajem_incs/WASM/Resorces/Resorces/Base/Partials/Edit/README.md)
- [Base page prerequisites](Monsajem_incs/WASM/Resorces/Resorces/Base/Preneeds/README.md)

---

## 14. نگاشت سریع قابلیت به فایل‌های سورس اصلی

| قابلیت | فایل‌های اولیه برای بررسی |
|---|---|
| Array abstraction | BasicFrameWorks/Datawork/Array/_Base/_Base.cs و Array/Array/Array_Base.cs |
| TreeBased Array | BasicFrameWorks/Datawork/Array/Tree/_Base.cs و فایل‌های هم‌پوشه |
| IPointerArray | BasicFrameWorks/Datawork/Array/_Base/Pointer.cs |
| Ordered Dictionary | BasicFrameWorks/Datawork/Dictionary/Base.cs |
| Cache explicit key | BasicFrameWorks/Datawork/Cache/CacheX1.cs |
| Cache input/range | BasicFrameWorks/Datawork/Cache/CacheHardDrive.cs |
| Convertors | BasicFrameWorks/Datawork/Convertors/FromTo.cs |
| Database Table | BasicFrameWorks/Datawork/DataBase/DatabaseInterface/KeyValueDatabase/0_Base.cs |
| DirectoryTable | BasicFrameWorks/Datawork/DataBase/FileDatabase/DirectoryTable.cs |
| DirBased Table | BasicFrameWorks/Datawork/DataBase/KeyValueDB/DirBased.cs |
| StreamTable | BasicFrameWorks/Datawork/DataBase/StreamDB/StreamTable.cs |
| StreamCollection | BasicFrameWorks/Datawork/Stream/StreamCollection/Base.cs |
| Serialization public entry | BasicFrameWorks/Datawork/Serialization/Serialization/Extentions.cs و _Base.cs |
| Serialization dispatch | پوشهٔ BasicFrameWorks/Datawork/Serialization/Serialization/ |
| Typed Network operations | BasicFrameWorks/Network/NetworkService/Service/Oprations_Async.cs |
| Network Client lifecycle | BasicFrameWorks/Network/NetworkService/Service/RequestClient.cs |
| HttpService routing | BasicFrameWorks/HttpService/Service.cs و Request.cs |
| Field Access / Reflection.Emit | BasicFrameWorks/DynamicAssembly/FieldControler.cs و سایر فایل‌های DynamicAssembly |
| WASM Page/View | WASM/Monsajem_Views/MyClass/Page.cs و فایل‌های Maker |
| DOM Bridge | WASM/MonsajemDomHelpers |

## 15. قاعدهٔ نهایی

**هدف استفاده از Monsajem.Incs این است که در پروژهٔ جدید، قابلیت‌های موجود کتابخانه دوباره از صفر ساخته نشوند.** ابتدا ماژول مناسب را پیدا کن، قرارداد عمومی آن را از README و سورس تأیید کن، سپس همان API را در طراحی جدید به‌کار ببر. اگر بخشی ناقص یا نامتناسب بود، آن را صریحاً مشخص کن و فقط همان بخشِ واقعاً موردنیاز را جایگزین یا تکمیل کن.
