# Katkıda bulunma

1. Depoyu çatallayın ve `main` dalından yeni bir dal açın.
2. .NET 10 SDK kurun; derleme ve test komutları [README](README.md#geliştirme) dosyasındadır.
3. Davranış değiştiren her düzeltme için test ekleyin, ardından çalıştırın:

   ```powershell
   dotnet test tests\UMToptimizer.Tests
   powershell -NoProfile -ExecutionPolicy Bypass -File tests\WindowsScript.Tests.ps1
   ```

4. Değişikliğin nedenini anlatan bir pull request açın.

`tests\WindowsE2E.Tests.ps1` sistemi gerçekten değiştirir; kendi bilgisayarınızda çalıştırmayın, CI çalıştırır.

Yeni bir Windows ayarı eklerken onu betikteki tabloya yazın: yedek ve geri yükleme aynı tablodan türetilir. Katkılarınız [MIT lisansı](LICENSE) ile yayımlanır.
