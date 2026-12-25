# Unity Permission Trace kullanımı

**0.1.0 önizleme · Unity 6 · MIT**

Unity içinde **Window → Package Management → Package Manager** menüsünü aç. **+ → Install package from tarball** seçeneğiyle `com.emredilek.permission-trace-0.1.0.tgz` dosyasını seç. Kaynak klasörünü kullanıyorsan **Install package from disk** seçeneğiyle `package.json` dosyasını da açabilirsin.

Aracın menüsü **Tools → Android → Permission Trace**. Diğer paketleri kurman gerekmez. Tüm işlem yerel dosyalar üzerinde gerçekleşir.

## İzinleri incele

1. **App bundle or manifest** alanında oyunun AAB dosyasını veya birleşik AndroidManifest.xml dosyasını seç. Tek başına AAB, son pakete giren izinleri gösterir.
2. Kaynakları görmek için aynı derlemenin **Merger report** ve **Matching bundle XML** dosyalarını ekle. **Find project files** mevcut Unity Gradle çıktılarını arar. Bir başka AAB seçtiğinde diğer alanları güncelle veya temizle.
3. **Run scan** ile tara. **Evidence** bölümünde izni bildiren modülleri incele. Birleştirme günlüğünde geçip pakete girmeyen izinler ayrı açıklanır.
4. **Save JSON** ile bu sürümü sakla. Sonraki taramada **Previous JSON report** alanına ekle. Eklenen ve kaldırılan izinleri, kapsamı veya kaynakları değişen kayıtları görebilirsin.
5. **Preview without SDK** alanına örneğin `com.example:adapter` yaz. Aynı izni bildiren başka kütüphaneler varsa sonuçta kalırlar. Bu yalnızca bildirilen kaynakların önizlemesidir. Gerçek sonucu yeni bir sürümde kontrol et.

**Dependency tree** alanı Gradle'ın releaseRuntimeClasspath bağımlılık ağacının metin çıktısını, **Unity library Gradle file** ise unityLibrary/build.gradle dosyasını kabul eder. Bu ikisi varsa dolaylı bağımlılık yolu ve Unity paket adı da gösterilebilir.

Araç izinleri silmez. Bir izin bildirimi verinin toplandığını veya mağaza ihlali olduğunu tek başına göstermez.

## Rapor ve komut satırı

**Save JSON** ve **Markdown** sonuçları yeni bir dosyaya kaydeder. **Copy** raporu panoya alır. Raporlarda uygulama ve kütüphane adları bulunabilir. Paylaşmadan önce incele.

Kaynak klasöründe .NET SDK 8 veya üzeriyle `dotnet run --project Tools~/Scan.csproj -- --help` komutu tüm seçenekleri gösterir. [Komut örnekleri](../README.md#command-line-and-ci)
