# Teşhis: Yüksek RAM kullanımı ve zaman zaman yavaşlayan site

**Özet:** Yüksek RAM kullanımı tek başına arıza değildir. Önce yavaşlama anında neyin beklendiğini ölçer, RAM artırmaya ölçüm bellek yetersizliğini gösterirse karar veririm.

## 1. Önce neyi, hangi araçla ölçerim?

Önce yavaşlamanın saatini ve etkilenen istekleri uygulama loglarından çıkarır, 20 arka plan görevinin çalışma saatleriyle karşılaştırırım. Sonra aynı zaman aralığında iki sunucuya bakarım:

| Nerede | Ne | Araç |
|---|---|---|
| SQL Server | En çok süren ve en çok veri okuyan sorgular, değişen planlar | Query Store |
| SQL Server | Neyin beklendiği: disk, kilit, sorgu belleği | `sys.dm_os_wait_stats` (iki ölçüm arasındaki fark), `sys.dm_exec_requests` |
| .NET | GC sonrası heap boyutu, GC süresi, thread pool kuyruğu, CPU | `dotnet-counters` |
| .NET | Heap sürekli büyüyorsa bellekte biriken nesneler | Aralıklı iki `dotnet-gcdump` |
| İki sunucu | Boş bellek ve diske sayfalama | Performance Monitor: `Available MBytes`, `Pages/sec` |

## 2. Yüksek RAM kullanımı ne zaman sorun değildir?

SQL Server okuduğu veriyi bellekte tutar ve işletim sistemi istemedikçe geri vermez. .NET de boş bellek varken heap'i hemen küçültmeyebilir. İkisi de beklenen davranıştır.

| Sorun değil | Sorun |
|---|---|
| Kullanım yüksek ama sabit | GC sonrası heap her saat büyüyor |
| İşletim sisteminde boş bellek var, sayfalama yok | Boş bellek tükeniyor, sayfalama yavaşlamayla birlikte artıyor |
| SQL Server'da disk ve bellek beklemesi düşük | `PAGEIOLATCH` veya `RESOURCE_SEMAPHORE` beklemeleri yavaşlama anında artıyor |

## 3. İlk değişikliklerim ve RAM önerisi

Her seferinde tek değişiklik yapar, aynı ölçümle karşılaştırırım:

1. **SQL Server bellek sınırı:** `max server memory` varsayılan olarak sınırsızdır. İşletim sistemine pay bırakacak şekilde ayarlarım.
2. **En pahalı sorgular:** Eksik index'i ekler, gereksiz sütunları ve tekrarlanan sorguları kaldırırım. Az veri okuyan sorgu hem diski hem belleği rahatlatır.
3. **Arka plan görevleri:** Aynı anda çalışan görev sayısını sınırlar, saatlerini dağıtır, büyük veriyi parça parça işletirim. Sonra görevleri web uygulamasından ayrı bir sürece taşırım; böylece kullanıcı istekleriyle aynı CPU, bellek ve thread'ler için yarışmazlar.
4. **Uygulama belleği:** Önbelleklere boyut ve süre sınırı koyar, dump'ta biriken nesnelerin kaynağını düzeltirim.

**RAM artırma önerisine yanıtım:** İlk adım olarak hayır. Sorun kilit, kötü sorgu veya çakışan görevlerse RAM yavaşlığı gidermez; bellek sızıntısıysa yalnızca geciktirir. Sorgular düzeltildikten sonra da sık kullanılan veri belleğe sığmıyor ve disk beklemesi sürüyorsa, ilgili sunucuda RAM artırmak doğru karardır.
