// HTTPS 인증서: 처음 켤 때 이 PC 전용으로 하나 만들어 계속 쓴다 (지문을 양쪽에서 비교하고 앱은 지문을 고정). 가진 인증서(PFX · PEM)로 바꿀 수 있음
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace RackUp;

public static class Cert
{
    static string P => Path.Combine(App.DataDir, "cert.bin");
    static string PfxPw => "mn";   // PFX 형식이 요구하는 값일 뿐, 보호는 Vault(DPAPI) 가 함
    public static X509Certificate2 Load(Config cfg)
    {
        // 잠깐 못 읽었다고 새로 만들면 지문이 바뀌어 등록한 앱과 다른 PC 가 모두 끊김: 다시 읽어 보고, 그래도 안 되면 바로 앞의 사본
        X509Certificate2 c = null; Store.Read(P, t => c = Open(Vault.OpenBytes(t) ?? throw new Exception("sealed for another user or PC"))); return c ?? New(cfg);
    }
    static X509Certificate2 Open(byte[] pfx) => X509CertificateLoader.LoadPkcs12(pfx, PfxPw, App.Win ? X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable : X509KeyStorageFlags.EphemeralKeySet | X509KeyStorageFlags.Exportable);
    public static X509Certificate2 New(Config cfg)
    {
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256); var r = new CertificateRequest("CN=RackUp " + U.Hex(U.Rand(3)), k, HashAlgorithmName.SHA256); var san = new SubjectAlternativeNameBuilder(); san.AddDnsName("localhost"); san.AddIpAddress(IPAddress.Loopback); san.AddIpAddress(IPAddress.IPv6Loopback);
        // PC 이름 · 주소는 넣지 않음: 인증서는 접속하는 누구에게나 보임
        r.CertificateExtensions.Add(san.Build()); r.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true)); r.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true)); r.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        using var c = r.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddYears(10)); var pfx = c.Export(X509ContentType.Pfx, PfxPw); try { Store.Write(P, Vault.Seal(pfx)); } catch (Exception ex) { Log.Write("cert: " + ex.Message); } Log.Write("new certificate " + Print(c)); return Open(pfx);
    }
    /// <summary>내 인증서 쓰기: PFX(base64)+암호 또는 PEM 두 개</summary>
    public static X509Certificate2 Import(string pfxB64, string pw, string pemCert, string pemKey)
    {
        X509Certificate2 c; try { c = !string.IsNullOrEmpty(pfxB64) ? X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(pfxB64), pw ?? "", X509KeyStorageFlags.Exportable) : X509Certificate2.CreateFromPem(pemCert, pemKey); } catch { throw new Fail("args", L.S("인증서나 암호가 맞지 않습니다.", "The certificate or password is not valid.")); }
        if (!c.HasPrivateKey) throw new Fail("args", L.S("개인 키가 들어 있지 않습니다.", "The private key is missing.")); if (c.NotAfter < DateTime.Now) throw new Fail("args", L.S("기한이 지난 인증서입니다.", "The certificate has expired."));
        var pfx = c.Export(X509ContentType.Pfx, PfxPw); Store.Write(P, Vault.Seal(pfx)); return Open(pfx);
    }
    /// <summary>지문 (SHA-256). 브라우저의 인증서 보기에 나오는 것과 같음</summary>
    public static string Print(X509Certificate2 c) => string.Join(":", SHA256.HashData(c.RawData).Select(b => b.ToString("X2")));
    public static string RawPfx() { try { var b = File.Exists(P) ? Vault.OpenBytes(File.ReadAllText(P)) : null; return b == null ? "" : Convert.ToBase64String(b); } catch { return ""; } }
}
