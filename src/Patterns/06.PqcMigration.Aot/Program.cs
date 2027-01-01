using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using WJb;

const long TotalRecords = 2_500;
const int BatchSize = 500;

Console.WriteLine("=== WJb v2: Post-Quantum Cryptography (ML-KEM + ML-DSA) Batch Migration ===");
Console.WriteLine($"Platform PQC Support -> ML-KEM: {MLKem.IsSupported}, ML-DSA: {MLDsa.IsSupported}");

if (!MLKem.IsSupported || !MLDsa.IsSupported)
{
    Console.WriteLine("ERROR: PQC algorithms require .NET 10+ on Windows 11 24H2+ (CNG) or Linux with OpenSSL 3.5+.");
    return;
}

// Ephemeral PQC key pairs generated once for self-contained demo execution
using var kemKeyPair = MLKem.GenerateKey(MLKemAlgorithm.MLKem768);
using var dsaKeyPair = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65);

var totalTimer = Stopwatch.StartNew();

await using var app = WJbApp.Create();

// Register typed PQC batch handler (bound at compile time via WJb Source Generators)
app.Map<PqcBatchJob>(async (PqcBatchJob job, CancellationToken ct) =>
{
    var batchSw = Stopwatch.StartNew();
    long currentId = job.LastId;
    int processedInBatch = 0;

    for (int i = 0; i < job.BatchSize && currentId < job.TotalTarget; i++)
    {
        ct.ThrowIfCancellationRequested();
        currentId++;

        // 1. Simulated legacy payload
        byte[] plaintext = Encoding.UTF8.GetBytes($"Record-{currentId}-SensitivePayload");

        // 2. ML-KEM-768 Key Encapsulation
        kemKeyPair.Encapsulate(out byte[] kemCiphertext, out byte[] sharedSecret);

        // 3. Symmetric AES-GCM encryption using ML-KEM derived shared secret
        byte[] nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        byte[] tag = new byte[AesGcm.TagByteSizes.MaxSize];
        byte[] encryptedPayload = new byte[plaintext.Length];

        using (var aes = new AesGcm(sharedSecret, AesGcm.TagByteSizes.MaxSize))
        {
            aes.Encrypt(nonce, plaintext, encryptedPayload, tag);
        }

        // 4. ML-DSA-65 Post-Quantum Digital Signature
        byte[] signature = dsaKeyPair.SignData(encryptedPayload);

        // Verify cryptographic round-trip on the first record of each batch
        if (i == 0)
        {
            VerifyPqcRoundTrip(kemKeyPair, dsaKeyPair, kemCiphertext, nonce, tag, encryptedPayload, signature, plaintext);
        }

        // Wipe derived symmetric key material from memory immediately
        CryptographicOperations.ZeroMemory(sharedSecret);
        processedInBatch++;
    }

    batchSw.Stop();
    Console.WriteLine($"[Batch] Processed IDs {job.LastId + 1}..{currentId} ({processedInBatch} records) in {batchSw.ElapsedMilliseconds} ms");

    // Enqueue the next batch explicitly only while records remain
    if (currentId < job.TotalTarget)
    {
        await app.EnqueueAsync(job with { LastId = currentId }, ct);
    }
})
.MaxConcurrency(2);

// Enqueue initial batch and run until queue is drained
await app.EnqueueAsync(new PqcBatchJob(LastId: 0, BatchSize: BatchSize, TotalTarget: TotalRecords));
await app.RunAsync();

totalTimer.Stop();
Console.WriteLine($"\n[DONE] Migrated {TotalRecords:N0} records in {totalTimer.ElapsedMilliseconds} ms " +
                  $"({TotalRecords / totalTimer.Elapsed.TotalSeconds:N0} records/sec).");

static void VerifyPqcRoundTrip(
    MLKem kem, MLDsa dsa, byte[] kemCiphertext, byte[] nonce, byte[] tag, byte[] ciphertext, byte[] signature, byte[] expectedPlaintext)
{
    if (!dsa.VerifyData(ciphertext, signature))
        throw new CryptographicException("ML-DSA signature verification failed!");

    byte[] decapsulatedSecret = kem.Decapsulate(kemCiphertext);
    byte[] decrypted = new byte[ciphertext.Length];

    using (var aes = new AesGcm(decapsulatedSecret, AesGcm.TagByteSizes.MaxSize))
    {
        aes.Decrypt(nonce, ciphertext, tag, decrypted);
    }

    CryptographicOperations.ZeroMemory(decapsulatedSecret);

    if (!decrypted.AsSpan().SequenceEqual(expectedPlaintext))
        throw new CryptographicException("ML-KEM + AES-GCM decryption mismatch!");
}

// ============================================================================
// Strongly-Typed Job Payload
// ============================================================================

public sealed record PqcBatchJob(long LastId, int BatchSize, long TotalTarget);
