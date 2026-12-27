# B2B Ürün Kataloğu

Tedarikçiden gelen büyük XML dosyasını içe aktaran, ürünleri TRY fiyatına göre listeleyen ve sipariş öncesinde stok ayıran katalog servisi.

> **Durum:** Zorunlu görevler (A, B, C ve D) tamamlandı, bonuslar yapılmadı. D görevinin yanıtı [DIAGNOSIS.md](DIAGNOSIS.md) dosyasındadır.

**Teknolojiler:** .NET 8 Web API, EF Core 8, SQL Server 2022, Docker Compose

## Çalıştırma

```bash
docker compose up --build
```

API `http://localhost:8080` adresinde açılır, şema otomatik oluşur. Veritabanına bu bilgisayardan `127.0.0.1,14333` ile bağlanılabilir.

Örnek veriyi üretmek için (Python 3 yeterlidir, Windows'ta komut `python` olabilir):

```bash
python3 generate_feed.py --out data/small.xml --products 1000
python3 generate_feed.py --out data/feed-1.xml
```

Aktarımı başlatmak ve durumunu görmek için:

```bash
curl -X POST http://localhost:8080/imports -H "Content-Type: application/json" -d '{"fileName":"small.xml"}'
curl http://localhost:8080/imports/{id}
```

Stok ayırmak, onaylamak ve stok durumunu görmek için:

```bash
curl -X POST http://localhost:8080/reservations -H "Content-Type: application/json" -d '{"items":[{"sku":"P0000001-1","quantity":5}]}'
curl -X POST http://localhost:8080/reservations/{id}/confirm
curl http://localhost:8080/variants/P0000001-1/stock
```

Ürünleri listelemek ve kuru değiştirmek için:

```bash
curl "http://localhost:8080/products?category=C012&minPrice=100&maxPrice=500&sort=price_asc&page=1&pageSize=20"
curl -X PUT http://localhost:8080/rates/USD -H "Content-Type: application/json" -d '{"rate": 41.25}'
```

`curl` komutları Bash (Windows'ta Git Bash) içindir, PowerShell'de aynen çalışmaz. Aynı istekler Visual Studio veya VS Code (REST Client eklentisi) ile açılabilen `src/Catalog.Api/B2BProductCatalog.http` dosyasında hazırdır.

## Testler

```bash
dotnet test
```

.NET 8 SDK (8.0.400 veya üstü bir 8.0 sürümü) ve çalışan bir Docker gerekir. Testler geçici bir SQL Server 2022 container'ı açar ve bitince siler. Eş zamanlılık testleri istekleri aynı veritabanına bağlı iki uygulama kopyasına dağıtır.

## Proje yapısı

```
B2BProductCatalog.sln
docker-compose.yml
generate_feed.py
DIAGNOSIS.md           D görevinin yanıtı
data/                  Üretilen XML dosyaları (depoya eklenmez)
src/Catalog.Api/
  Program.cs           Servis kayıtları ve başlatma
  Controllers/         HTTP uçları
  DTOs/                İstek ve yanıt modelleri
  Services/            XML okuma, toplu yazma ve arka plan işleri
  Models/              Uygulama içinde taşınan, veritabanında karşılığı olmayan modeller
  Entity/              Veritabanı tablolarının sınıfları
  Data/                DbContext, migration başlatma, SQL kilidi ve ortak SQL
  Migrations/          EF Core migration'ları
tests/Catalog.Tests/   Gerçek SQL Server üzerinde çalışan testler
```

## Gereksinimler

Durum: ⬜ başlamadı, 🟡 sürüyor, ✅ test edildi

### Ortam

| No | Gereksinim | Durum |
|---|---|---|
| O1 | .NET 8 Web API, EF Core 8, SQL Server 2022 | ✅ |
| O2 | `docker compose up` ile açılış, otomatik şema | ✅ |
| O3 | Servis adları `api` ve `db`, API `http://localhost:8080` adresinde | ✅ |
| O4 | `./data` klasörü `api` içinde `/data` olarak bağlı | ✅ |
| O5 | `api`: 512 MB bellek ve 512 MB `memswap_limit` | ✅ |
| O6 | `db`: 3 GB bellek ve `MSSQL_MEMORY_LIMIT_MB=2458` | ✅ |

### A. XML içe aktarımı

| No | Gereksinim | Durum |
|---|---|---|
| A1 | `POST /imports` arka planda işler, `202` ve `id` döner | ✅ |
| A2 | `GET /imports/{id}`: `status` (`Running`, `Completed`, `Failed`), `recordsRead`, `invalidRecords` | ✅ |
| A3 | Ürün `code`, varyant `sku` ile tanınır; yoksa eklenir, varsa güncellenir | ✅ |
| A4 | Adı boş, fiyatı negatif, stoğu sayı olmayan veya para birimi bilinmeyen ürün tamamen reddedilir, nedeni kaydedilir, aktarım sürer | ✅ |
| A5 | Dosyada tekrar eden üründe son geçerli kayıt esastır | ✅ |
| A6 | Yarıda kesilmiş aktarımdan sonra bile yeniden işleme doğru sonuç verir, kayıtlar çoğalmaz | ✅ |

### B. Ürün listeleme

| No | Gereksinim | Durum |
|---|---|---|
| B1 | İsteğe bağlı `category`, `brand`, `minPrice`, `maxPrice` filtreleri | ✅ |
| B2 | `price_asc` / `price_desc` sıralaması, eşit fiyatta `code` sırası | ✅ |
| B3 | Sayfalama, `pageSize` en fazla 100, yanıtta `items` ve `totalCount` | ✅ |
| B4 | Fiyat, en ucuz varyantın TRY karşılığıdır (liste fiyatı × kur, iki ondalık) | ✅ |
| B5 | `PUT /rates/{currency}` sonrası yeni kur en geç 60 saniyede fiyata, filtreye ve sıralamaya yansır | ✅ |

### C. Stok rezervasyonu

| No | Gereksinim | Durum |
|---|---|---|
| C1 | `POST /reservations` başarılıysa `201`, `id` ve `status` döner | ✅ |
| C2 | `GET /variants/{sku}/stock`: `onHand`, `reserved`, `available` | ✅ |
| C3 | `available = onHand − reserved` hiçbir zaman sıfırın altına düşmez | ✅ |
| C4 | Kalemlerin ya hepsi ayrılır ya hiçbiri; stok yetmezse `409` | ✅ |
| C5 | Onay `onHand` ve `reserved` değerlerinden, iptal yalnızca `reserved` değerinden düşer | ✅ |
| C6 | Aynı işlemin tekrarı `200` döner ve stoğu değiştirmez; çelişen işlem `409` döner | ✅ |
| C7 | Kurallar eş zamanlı isteklerde ve birden fazla uygulama kopyasında geçerlidir | ✅ |
| C8 | Son stok yarışı, gerçek SQL Server üzerinde otomatik testle doğrulanır | ✅ |

### D. Teşhis, teslim ve bonus

| No | Gereksinim | Durum |
|---|---|---|
| D1 | `DIAGNOSIS.md`, en fazla 1 sayfa | ✅ |
| T1 | README: komutlar, kararlar, index gerekçeleri, süre ve bellek ölçümü, eksikler | ✅ |
| T2 | `generate_feed.py` kökte, üretilen XML dosyaları depoda değil | ✅ |
| X1 | Bonus: `Idempotency-Key`; aynı gövde aynı rezervasyonu, farklı gövde `422` döner | ⬜ |
| X2 | Bonus: `RESERVATION_TTL_SECONDS` (varsayılan 900); süresi geçen onaylanamaz (`409`), stok 30 saniyede serbest kalır | ⬜ |

**Kapsam dışı:** arayüz, kimlik doğrulama, ödeme, mesaj kuyruğu, canlıya kurulum. Aktif rezervasyon varken yapılan içe aktarım da ele alınmaz.

## Yol haritası

| Aşama | İçerik | Karşıladığı | Tamamlanma ölçütü |
|---|---|---|---|
| 0 | Geliştirme ortamı, Git, kurallar | T2 | Gerekli araçlar çalışıyor |
| 1 | Docker Compose, API iskeleti, şema | O1-O6 | Boş volume ile tek komutla açılıyor, sınırlar doğrulandı |
| 2 | İçe aktarma, `small.xml` ile | A1-A6 | Sayılar `.summary.json` ile aynı, ikinci çalıştırma sonucu değiştirmiyor |
| 3 | `feed-1.xml` ile ölçüm ve kesinti denemesi | A6, O5 | Bellek sınırı aşılmadan tamamlanıyor, kesinti sonrası sonuç doğru |
| 4 | Rezervasyon ve yarış testleri | C1-C8 | Stok eksiye düşmüyor, iki uygulama kopyasında da doğru |
| 5 | Listeleme, kurlar, index'ler | B1-B5 | Sonuçlar doğru, sorgu planları index'leri kullanıyor |
| 6 | Teşhis yazısı ve README | D1, T1 | Belgeler eksiksiz |
| 7 | Bonuslar | X1, X2 | Yarış altında test edildi |
| 8 | Temiz kopyadan son kontrol | Hepsi | Yeni klonda kurulum ve testler geçiyor |

1. aşama her şeyin temelidir. 3, 4 ve 5. aşamalar 2. aşamanın verisine dayanır. Index'ler gerçek hacim gerektirdiği için 3. aşamadan sonra gelir. Bonuslar, zorunlu kısım tamamlanmadan başlamaz.

## Teknik kararlar

### Verilen kararlar

| Karar | Neden | Bedeli |
|---|---|---|
| Ürünün TRY fiyatı saklanır, kur değişince yeniden hesaplanır | Fiyat filtresi ve sıralaması index kullanabilir; okuma, kur değişiminden çok daha sıktır | Kur değişimi çok sayıda ürünü güncelleyebilir |
| Aktarım sürerken kısmen güncellenmiş veri görülebilir | Kısa transaction'lar daha az kilit ve log kullanır | Okuyucular geçici olarak eski ve yeni ürünleri birlikte görür |

### Karar noktaları

Her karar, ilgili aşama başlamadan verilir. Seçenekler, karar verildikten sonra da listede kalır.

| Aşama | Karar | Seçenekler | Sonuç |
|---|---|---|---|
| 1 | Proje yapısı | Tek API ve test projesi / çok katmanlı çözüm | ✅ Tek API ve test projesi: kapsam küçük, akışı izlemek kolay. API içinde türe göre klasörler kullanılır |
| 1 | Birincil anahtar | `code` ve `sku` / ayrı sayısal kimlik | ✅ `code` ve `sku`: case kayıtları bunlarla tanımlıyor |
| 1 | Açıklama metni | Ürün tablosunda / ayrı tabloda | ✅ Ayrı tabloda: uzun metin listeleme sorgularına yük olmaz |
| 1 | Şemanın uygulanması | API açılışında kilitli migration / ayrı migration adımı | ✅ API açılışında kilitli migration: tek komutla kurulum, kopyalar çakışmaz |
| 1 | Kodların karşılaştırılması | Birebir (büyük/küçük harf duyarlı) / harf duyarsız | ✅ Birebir: `P1-a` ve `P1-A` farklıdır; SQL Server tarafında C# ile uyumlu BIN2 collation kullanılır |
| 1 | Negatif stok | Ürünü reddetme / kabul etme | ✅ Ürünü reddetme: neden `ImportErrors` tablosuna yazılır, veritabanında `OnHand >= 0` kontrolü bulunur |
| 1 | API yazım biçimi | Controller / Minimal API | ✅ Controller: hatalı isteğe otomatik `400` döner |
| 1 | Veritabanı parolası | Compose'da varsayılan / yalnızca `.env` | ✅ Compose'da varsayılan: tek komutla açılır; `MSSQL_SA_PASSWORD` ile değiştirilebilir, yalnızca yerel kullanım içindir |
| 1 | Veritabanına dışarıdan erişim | Yalnızca `127.0.0.1:14333` / kapalı | ✅ Yalnızca `127.0.0.1:14333`: tablolar ve sorgu planları incelenebilir |
| 2 | Toplu yazma | Ara tablo ve küme bazlı SQL / tablo değerli parametre / EF Core | ✅ 1.000 ürünlük partiler `SqlBulkCopy` ile geçici tabloya, oradan tek transaction'da asıl tablolara: bellek kullanımı dosya boyutuna bağlı değil |
| 2 | Yarım kalan ve eş zamanlı aktarımlar | Baştan işleme / kaldığı yerden devam; sıraya alma / reddetme | ✅ Kesilen aktarım baştan işlenir, aynı anda tek aktarım çalışır, diğerleri sırada `Running` görünür |
| 4 | Stok eş zamanlılığı | Koşullu `UPDATE` / kötümser kilit / iyimser kontrol | ✅ SKU sırasıyla koşullu `UPDATE`: kontrol ve yazma tek adımdır |
| 5 | Fiyat yenileme | `PUT` isteği içinde / arka planda | ✅ `PUT` isteği içinde: istek dönünce yeni kur her yerde geçerlidir |
| 5 | Listeleme index'leri | Dar 3 index / kapsayan 3 index / kapsayan 4 index | ✅ Kapsayan 3 index: ölçümler "Index gerekçeleri" bölümünde |

### Veri erişimi

Varsayılan tercih EF Core'dur; SQL yalnızca EF Core'un karşılamadığı yerde kullanılır.

| İşlem | Teknoloji | Neden |
|---|---|---|
| Kayıt işlemleri ve ürün listeleme | EF Core | Takibi kolay, parametreler ve türler modelden gelir |
| Rezervasyon | EF Core (`ExecuteUpdateAsync`) ve açık transaction | Kontrol ve yazma tek `UPDATE` olur, kayıt önce belleğe okunmaz |
| Kur güncelleme | EF Core transaction'ı ve iki kısa SQL | Tablo kilidinin LINQ karşılığı yoktur; fiyat formülü aktarımla ortak kalır |
| Toplu aktarım | `SqlBulkCopy` ve ham SQL | Yaklaşık 600.000 varyantı EF Core ile izlemek bellek ve komut sayısı açısından uygun değildir |

`SqlBulkCopy` hız içindir ve yalnızca geçici tablolara yazar. Doğruluğu, asıl tabloları güncelleyen transaction sağlar.

## Varsayımlar

Case'in açık bıraktığı davranışlar, kararlaştırıldıkça buraya eklenir.

- Ürün ve varyant kodlarında büyük ve küçük harf farklı kabul edilir.
- Varyantlarından birinin stoğu negatif olan ürün, hatalı kayıt sayılır ve tamamen reddedilir.
- Şemaya sığmayan veya fiyatı hesaplanamayan ürünler de reddedilir: varyantı olmayan, kodu boş, çok uzun ya da ASCII dışı olan, fiyatı sayı olmayan veya 1 milyarı aşan ürünler.
- Kodların başındaki ve sonundaki boşluklar kırpılır.
- Yeni dosyada yer almayan ürün ve varyantlar silinmez.
- `/data` dışına çıkan dosya adı `400`, olmayan dosya `404` alır.
- Rezervasyon isteğinde tekrarlanan SKU'ların miktarları toplanır. Olmayan SKU `404`, geçersiz miktar `400` alır.
- Yeni rezervasyonun durumu `Pending` olur; sonra `Confirmed` veya `Cancelled` durumuna geçer.
- `sort` verilmezse ürünler `code` sırasıyla döner. Azalan fiyat sıralamasında da eşit fiyatlar artan `code` sırasındadır.
- Geçersiz `sort`, `page` veya 100'den büyük `pageSize` sessizce düzeltilmez, `400` alır.
- Fiyat, TRY'ye çevrilirken yarım kuruş yukarı yuvarlanır (4,125 → 4,13).
- Sıfır veya negatif kur, bilinmeyen para birimi ve TRY kurunu değiştirme isteği reddedilir.

## Geliştirme kuralları

- Gereksinimler case metnindeki haliyle uygulanır.
- Bir soyutlama ancak bugün çözdüğü somut bir sorun varsa eklenir.
- Stok doğruluğu uygulama belleğine değil, veritabanına dayanır.
- Dosya ve veri akış halinde veya sınırlı partilerle işlenir; tamamı belleğe alınmaz.
- Para değerleri `decimal` ile tutulur, TRY dönüşümü tek yerde yapılır.
- Test edilmeyen görev tamamlanmış sayılmaz. Stok ve SQL davranışı gerçek SQL Server üzerinde test edilir.
- Her tamamlanan görev ayrı ve anlamlı bir commit olur.

## Ölçümler

`feed-1.xml` (686 MB, 200.393 kayıt), compose'daki bellek sınırlarıyla. Bilgisayar: Intel i7-11600H, 16 GB RAM, Windows 11 üzerinde Docker Desktop.

| Ölçüm | Sonuç |
|---|---|
| Boş veritabanına aktarım | 110 saniye (listeleme index'leri eklenmeden önce 86) |
| Aynı dosyanın yeniden aktarımı (tüm satırlar güncellenir) | 121 saniye |
| API sürecinin en yüksek belleği | 266 MB (sınır 512 MB) |
| API container'ının en yüksek belleği | 197 MB |
| `PUT /rates/USD` | yaklaşık 3 saniye |

Aktarımdan sonra okunan, hatalı, ürün ve varyant sayıları `feed-1.xml.summary.json` ile aynıdır.

**Nasıl ölçüldü?**

- Süre: `Imports` tablosundaki `StartedAt` ve `FinishedAt` farkı. Yeniden aktarımda sırada bekleme süresi hariçtir.
- Süreç belleği: aktarım bitince `docker compose exec api grep VmHWM /proc/1/status`. Sürecin açılıştan beri ulaştığı en yüksek değerdir.
- Kur değişimi: isteğin toplam süresi. Yanıt döndüğünde bütün fiyatlar yeni kurla güncellenmiştir.
- Container belleği: `docker compose exec api cat /sys/fs/cgroup/memory.peak`

**Kesinti denemesi:** Aktarım yaklaşık 69.000 kayıt okunmuşken `docker kill --signal KILL` ile kesildi. API yeniden açılınca aktarım yeni istek gerekmeden baştan işlendi. Sonuç, kesintisiz aktarımla satır sayıları, stok ve fiyat toplamları ve içerik özeti (`CHECKSUM_AGG`) bakımından aynı çıktı.

## Index gerekçeleri

199.020 ürünle, bir sayfa (20 ürün) için okunan 8 KB'lık veri sayfası sayısı (`SET STATISTICS IO`):

| Sorgu | Index yok | Dar 3 index | Kapsayan 3 index (seçilen) | Kapsayan 4 index |
|---|---|---|---|---|
| Kategori, artan fiyat | 3010 | 64 | 3 | 3 |
| Kategori, azalan fiyat | 3010 | 3010 | 14 | 14 |
| Marka, artan fiyat | 3010 | 64 | 3 | 3 |
| Fiyat aralığı, artan fiyat | 3010 | 64 | 3 | 3 |
| Filtresiz, azalan fiyat | 3174 | 3174 | 2096 | 3 |
| Index boyutu | - | 19 MB | 46 MB | 62 MB |

| Index | Neden |
|---|---|
| `(Category, PriceTry) INCLUDE (Name, Brand)` | Eşitlikle aranan kategori başta, sıralanan fiyat sonda: ürünler hazır sıralı okunur |
| `(Brand, PriceTry) INCLUDE (Name, Category)` | Aynı gerekçe, marka filtresi için |
| `(PriceTry) INCLUDE (Name, Category, Brand)` | Kategori ve marka verilmeden yapılan fiyat filtresi ve sıralaması |

- `INCLUDE` sütunları sayesinde ana tabloya gidilmez. Bunlar olmadan SQL Server, azalan fiyat sorgusunda index yerine bütün tabloyu taramayı seçti.
- Kategori ve marka birlikte verildiğinde ayrı index gerekmedi: fiyat aralığıyla birlikte 4 okuma yetti.
- Eşit fiyatlarda `code` hep artan olduğu için azalan sıralama index'in tersten okunmasıyla karşılanamaz. Filtresiz azalan sıralama yaklaşık 30 ms sürdüğü için dördüncü index eklenmedi.
- Bedeli: boş veritabanına aktarım 86 saniyeden 110 saniyeye, USD kurunun değişmesi yaklaşık 1 saniyeden 3 saniyeye çıktı.

## Bilinen eksikler

- Uygulamayı her seferinde çökerten bir dosya, her açılışta yeniden denenir. `Imports` tablosuna deneme sayacı eklenip birkaç denemeden sonra `Failed` yapılabilir.
- Ret nedenleri yalnızca `ImportErrors` tablosunda durur. `GET /imports/{id}/errors` gibi sayfalı bir uç eklenebilir.
- Kur değişimi, fiyatlar güncellenene kadar yanıt vermez (199.020 üründe yaklaşık 3 saniye). Ürün sayısı çok artarsa güncelleme arka plana alınabilir.
- `totalCount` her istekte yeniden sayılır ve ileri sayfalarda atlanan satırlar da okunur. Yük artarsa sayı kısa süreli önbelleğe alınabilir, sayfalama son görülen kayda göre yapılabilir.
- API veritabanına `sa` kullanıcısıyla bağlanır. Canlı ortamda yetkisi sınırlı bir kullanıcı ve depo dışında tutulan bir parola gerekir.
- Bonuslar (`Idempotency-Key` ve rezervasyon süre dolumu) yapılmadı. Nasıl tamamlanacakları:
  - `Idempotency-Key`: `Reservations` tablosuna anahtar, gövde özeti ve anahtar için benzersiz index eklenir. Satır stoktan önce yazılır; aynı anahtarla gelen ikinci istek ilk rezervasyonu, gövde farklıysa `422` alır.
  - Süre dolumu: onay sırasında süre kontrol edilir ve süresi geçen rezervasyon `409` alır. 10 saniyede bir çalışan arka plan görevi, süresi dolanları kapatıp stoğu serbest bırakır.
