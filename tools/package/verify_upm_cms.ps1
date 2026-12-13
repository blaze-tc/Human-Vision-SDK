# Verify the signature and issuer chain before reading any attestation claims.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Security.Cryptography.Pkcs
$buffer = [System.IO.MemoryStream]::new()
[Console]::OpenStandardInput().CopyTo($buffer)
$cms = [System.Security.Cryptography.Pkcs.SignedCms]::new()
$cms.Decode($buffer.ToArray())
if ($cms.Detached -or $cms.SignerInfos.Count -ne 1) { throw 'Expected one encapsulated Unity signature' }
$cms.CheckSignature($false)
$cert = $cms.SignerInfos[0].Certificate
if ($null -eq $cert -or $cert.Subject -notmatch '(^|, )O=Unity Technologies (SF|ApS)(,|$)') {
    throw 'Unexpected package attestation signer'
}
# SignedCms does not itself verify an RFC 3161 token in unsigned attributes.
$signer = $cms.SignerInfos[0]
if ($signer.UnsignedAttributes.Count -gt 0) {
    $attr = $signer.UnsignedAttributes[0]
    if ($signer.UnsignedAttributes.Count -ne 1 -or $attr.Oid.Value -ne '1.2.840.113549.1.9.16.2.14' -or $attr.Values.Count -ne 1) {
        throw 'Unrecognized timestamp attributes'
    }
    $raw = $attr.Values[0].RawData
    $token = $null
    $tsa = $null
    $read = 0
    if (-not [System.Security.Cryptography.Pkcs.Rfc3161TimestampToken]::TryDecode(
            [System.ReadOnlyMemory[byte]]::new($raw), [ref]$token, [ref]$read) -or $read -ne $raw.Length -or
            -not $token.VerifySignatureForSignerInfo($signer, [ref]$tsa)) {
        throw 'Invalid timestamp or binding to package signer'
    }
    $token.AsSignedCms().CheckSignature($false)
    $issued = $token.TokenInfo.Timestamp.UtcDateTime
    if ($issued -lt $cert.NotBefore.ToUniversalTime() -or $issued -gt $cert.NotAfter.ToUniversalTime()) {
        throw 'Timestamp is outside signer validity'
    }
}
[Console]::OpenStandardOutput().Write($cms.ContentInfo.Content,0,$cms.ContentInfo.Content.Length)
