# Değişiklikler

## v1.0.3
- `config.json` dosyası bulunamadığında (ör. `.exe` yanlışlıkla ayrı bir yere
  taşınmışsa) artık göze çarpan, kırmızımsı bir uyarı şeridi gösteriliyor.
  Önceden bu sessizce Yerel moda düşüyordu ve kolayca fark edilmiyordu —
  personel "Gönder"in neden çalışmadığını anlamadan Yerel Kaydet'le devam
  edebiliyordu.

## v1.0.2
- Çeviri ekranındaki düzen dengesizliği düzeltildi: İngilizce metin uzun olduğunda
  sağdaki çeviri kutusu artık 160px'de kesilmiyor, tam boyuyla büyüyor; metin satır
  sonuna geldiğinde doğru şekilde alt satıra kayıyor. Aynı düzeltme, pencere
  küçültüldüğünde içeriğin yatay taşıp kaydırma gerektirmesini de çözüyor
  (önceden, sanallaştırılmış listede metin kutuları genişliği sınırsızmış gibi
  ölçülüyordu).
- Dosya adı/asset referansı olan satırlar (ör. "...paymentLogos[0].file") artık
  hiçbir filtrede/aramada gösterilmiyor ve ilerleme sayaçlarına dahil edilmiyor —
  bunlar zaten her dilde aynı kalması gereken değerler, çeviri gerektirmiyordu.

## v1.0.1
- Otomatik güncelleme mekanizmasının ilk canlı testi (işlevsel bir değişiklik yok;
  "Hakkında" ekranındaki sürüm numarası artık güncellemenin gerçekten uygulandığını
  doğrulamak için kullanılabilir).

## v1.0.0
- İlk sürüm.
