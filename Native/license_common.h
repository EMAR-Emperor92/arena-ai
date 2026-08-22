// Shared license engine for کانکت وایفای (offline, HMAC-SHA256 signed keys).
#pragma once

#include <windows.h>
#include <string>
#include <vector>
#include <cstdint>
#include <cstring>
#include <cstdlib>

namespace lic {

typedef std::vector<uint8_t> Bytes;

static inline uint32_t rotr(uint32_t x, int n) { return (x >> n) | (x << (32 - n)); }

// ---- SHA-256 -------------------------------------------------------------
inline Bytes Sha256(const uint8_t* data, size_t len)
{
    static const uint32_t K[64] = {
        0x428a2f98,0x71374491,0xb5c0fbcf,0xe9b5dba5,0x3956c25b,0x59f111f1,0x923f82a4,0xab1c5ed5,
        0xd807aa98,0x12835b01,0x243185be,0x550c7dc3,0x72be5d74,0x80deb1fe,0x9bdc06a7,0xc19bf174,
        0xe49b69c1,0xefbe4786,0x0fc19dc6,0x240ca1cc,0x2de92c6f,0x4a7484aa,0x5cb0a9dc,0x76f988da,
        0x983e5152,0xa831c66d,0xb00327c8,0xbf597fc7,0xc6e00bf3,0xd5a79147,0x06ca6351,0x14292967,
        0x27b70a85,0x2e1b2138,0x4d2c6dfc,0x53380d13,0x650a7354,0x766a0abb,0x81c2c92e,0x92722c85,
        0xa2bfe8a1,0xa81a664b,0xc24b8b70,0xc76c51a3,0xd192e819,0xd6990624,0xf40e3585,0x106aa070,
        0x19a4c116,0x1e376c08,0x2748774c,0x34b0bcb5,0x391c0cb3,0x4ed8aa4a,0x5b9cca4f,0x682e6ff3,
        0x748f82ee,0x78a5636f,0x84c87814,0x8cc70208,0x90befffa,0xa4506ceb,0xbef9a3f7,0xc67178f2 };
    uint32_t h[8] = { 0x6a09e667,0xbb67ae85,0x3c6ef372,0xa54ff53a,0x510e527f,0x9b05688c,0x1f83d9ab,0x5be0cd19 };

    uint64_t bitlen = (uint64_t)len * 8;
    size_t padded = ((len + 8) / 64 + 1) * 64;
    Bytes msg(padded, 0);
    memcpy(msg.data(), data, len);
    msg[len] = 0x80;
    for (int i = 0; i < 8; i++) msg[padded - 1 - i] = (uint8_t)(bitlen >> (8 * i));

    for (size_t off = 0; off < padded; off += 64)
    {
        uint32_t w[64];
        for (int i = 0; i < 16; i++)
            w[i] = ((uint32_t)msg[off + i * 4] << 24) | ((uint32_t)msg[off + i * 4 + 1] << 16) |
                   ((uint32_t)msg[off + i * 4 + 2] << 8) | (uint32_t)msg[off + i * 4 + 3];
        for (int i = 16; i < 64; i++)
        {
            uint32_t s0 = rotr(w[i - 15], 7) ^ rotr(w[i - 15], 18) ^ (w[i - 15] >> 3);
            uint32_t s1 = rotr(w[i - 2], 17) ^ rotr(w[i - 2], 19) ^ (w[i - 2] >> 10);
            w[i] = w[i - 16] + s0 + w[i - 7] + s1;
        }
        uint32_t a = h[0], b = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], hh = h[7];
        for (int i = 0; i < 64; i++)
        {
            uint32_t S1 = rotr(e, 6) ^ rotr(e, 11) ^ rotr(e, 25);
            uint32_t ch = (e & f) ^ (~e & g);
            uint32_t t1 = hh + S1 + ch + K[i] + w[i];
            uint32_t S0 = rotr(a, 2) ^ rotr(a, 13) ^ rotr(a, 22);
            uint32_t maj = (a & b) ^ (a & c) ^ (b & c);
            uint32_t t2 = S0 + maj;
            hh = g; g = f; f = e; e = d + t1; d = c; c = b; b = a; a = t1 + t2;
        }
        h[0] += a; h[1] += b; h[2] += c; h[3] += d; h[4] += e; h[5] += f; h[6] += g; h[7] += hh;
    }

    Bytes out(32);
    for (int i = 0; i < 8; i++) { out[i * 4] = h[i] >> 24; out[i * 4 + 1] = h[i] >> 16; out[i * 4 + 2] = h[i] >> 8; out[i * 4 + 3] = h[i]; }
    return out;
}

// ---- HMAC-SHA256 ---------------------------------------------------------
inline Bytes HmacSha256(const Bytes& key, const uint8_t* data, size_t len)
{
    Bytes k = key;
    if (k.size() > 64) k = Sha256(k.data(), k.size());
    k.resize(64, 0);
    Bytes ipad(64), opad(64);
    for (int i = 0; i < 64; i++) { ipad[i] = k[i] ^ 0x36; opad[i] = k[i] ^ 0x5c; }
    Bytes inner(64 + len);
    memcpy(inner.data(), ipad.data(), 64);
    if (len) memcpy(inner.data() + 64, data, len);
    Bytes h1 = Sha256(inner.data(), inner.size());
    Bytes outer(96);
    memcpy(outer.data(), opad.data(), 64);
    memcpy(outer.data() + 64, h1.data(), 32);
    return Sha256(outer.data(), outer.size());
}

// ---- Base32 (RFC 4648, A-Z 2-7) ------------------------------------------
static const char* const B32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

inline Bytes Base32Decode(const std::string& s)
{
    Bytes out;
    uint32_t buf = 0; int bits = 0;
    for (char ch : s)
    {
        if (ch == '=') break;
        char u = (char)toupper((unsigned char)ch);
        const char* p = strchr(B32, u);
        if (!p) return Bytes();
        buf = (buf << 5) | (uint32_t)(p - B32);
        bits += 5;
        if (bits >= 8) { bits -= 8; out.push_back((uint8_t)(buf >> bits)); }
    }
    return out;
}

inline std::string Base32Encode(const Bytes& in)
{
    std::string out;
    uint32_t buf = 0; int bits = 0;
    for (uint8_t b : in)
    {
        buf = (buf << 8) | b; bits += 8;
        while (bits >= 5) { bits -= 5; out += B32[(buf >> bits) & 31]; }
    }
    if (bits > 0) out += B32[(buf << (5 - bits)) & 31];
    return out;
}

// ---- Signing secret (obfuscated) -----------------------------------------
inline Bytes Secret()
{
    static const uint8_t enc[32] = {
        0x3a,0x9c,0x41,0x7e,0xb2,0x08,0x5f,0x93,0xc6,0x1d,0x7a,0xe4,0x28,0x55,0x91,0x0f,
        0x6b,0xad,0x33,0xf7,0x8c,0x12,0x4d,0xbe,0xe0,0x71,0x29,0x5c,0x9a,0x07,0x48,0xd6 };
    static const uint8_t msk[32] = {
        0x5c,0x2a,0x7f,0x11,0x94,0x63,0x0e,0xc8,0xa3,0x5e,0x1b,0x86,0x47,0x2d,0xe9,0x70,
        0x04,0x9f,0x58,0xb6,0xf1,0x6d,0x23,0x8a,0x97,0x3e,0x52,0x0c,0xd9,0x68,0x1f,0xaa };
    Bytes s(32);
    for (int i = 0; i < 32; i++) s[i] = enc[i] ^ msk[i];
    return s;
}

// ---- Text helpers --------------------------------------------------------
inline std::string WideToUtf8(const std::wstring& w)
{
    if (w.empty()) return "";
    int n = WideCharToMultiByte(CP_UTF8, 0, w.c_str(), (int)w.size(), nullptr, 0, nullptr, nullptr);
    std::string s(n, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.c_str(), (int)w.size(), &s[0], n, nullptr, nullptr);
    return s;
}

inline std::wstring Utf8ToWide(const std::string& s)
{
    if (s.empty()) return L"";
    int n = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), nullptr, 0);
    std::wstring w(n, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), &w[0], n);
    return w;
}

// ---- Time ----------------------------------------------------------------
static const ULONGLONG EPOCH_2020 = 132223104000000000ULL; // 2020-01-01 (FILETIME)

inline int TodayDays()
{
    FILETIME ft; GetSystemTimeAsFileTime(&ft);
    ULONGLONG t = ((ULONGLONG)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
    if (t < EPOCH_2020) return 0;
    return (int)((t - EPOCH_2020) / 864000000000ULL);
}

// ---- License encode / verify ---------------------------------------------
struct LicenseInfo
{
    bool valid = false;
    bool expired = false;
    int edition = 0;      // 0 = Standard, 1 = Pro
    int daysTotal = 0;    // 0 = unlimited
    int daysLeft = 0;
    std::wstring name;
};

inline std::wstring NormalizeKey(const std::wstring& raw)
{
    std::wstring s;
    for (wchar_t c : raw)
    {
        if (c == L'-' || c == L' ' || c == L'\t' || c == L'\r' || c == L'\n') continue;
        s += (wchar_t)towupper(c);
    }
    if (s.rfind(L"CW", 0) == 0) s = s.substr(2);
    return s;
}

inline std::wstring EncodeLicense(int edition, int days, const std::wstring& name)
{
    Bytes payload;
    payload.push_back(1);                                  // version
    payload.push_back((uint8_t)(edition ? 1 : 0));         // edition
    payload.push_back(0);                                  // flags (reserved)
    payload.push_back((uint8_t)(days & 0xff));
    payload.push_back((uint8_t)((days >> 8) & 0xff));
    int issue = TodayDays();
    payload.push_back((uint8_t)(issue & 0xff));
    payload.push_back((uint8_t)((issue >> 8) & 0xff));
    uint32_t salt = (uint32_t)((uintptr_t)&salt) ^ (uint32_t)GetTickCount() ^ 0x9e3779b9u;
    for (int i = 0; i < 4; i++) payload.push_back((uint8_t)(salt >> (8 * i)));

    std::string u8 = WideToUtf8(name);
    if (u8.size() > 20) u8.resize(20);
    payload.push_back((uint8_t)u8.size());
    payload.insert(payload.end(), u8.begin(), u8.end());

    Bytes mac = HmacSha256(Secret(), payload.data(), payload.size());
    payload.insert(payload.end(), mac.begin(), mac.begin() + 10);

    std::string b32 = Base32Encode(payload);
    std::wstring key = L"CW";
    for (size_t i = 0; i < b32.size(); i += 5)
    {
        key += L"-";
        key.append(b32.begin() + i, b32.begin() + (i + 5 < b32.size() ? i + 5 : b32.size()));
    }
    return key;
}

inline LicenseInfo VerifyLicense(const std::wstring& raw)
{
    LicenseInfo li;
    std::wstring norm = NormalizeKey(raw);
    if (norm.empty()) return li;

    std::string ascii;
    for (wchar_t c : norm) ascii += (char)c;
    Bytes bin = Base32Decode(ascii);
    if (bin.size() < 12 + 10) return li;
    if (bin[0] != 1) return li;

    size_t nameLen = bin[11];
    if (12 + nameLen + 10 != bin.size()) return li;

    Bytes payload(bin.begin(), bin.end() - 10);
    Bytes mac(bin.end() - 10, bin.end());
    Bytes expect = HmacSha256(Secret(), payload.data(), payload.size());

    bool match = expect.size() >= 10;
    if (match)
    {
        uint8_t r = 0;
        for (int i = 0; i < 10; i++) r |= (uint8_t)(expect[i] ^ mac[i]);
        match = (r == 0);
    }
    if (!match) return li;

    li.valid = true;
    li.edition = payload[1];
    li.daysTotal = payload[3] | (payload[4] << 8);
    int issue = payload[5] | (payload[6] << 8);
    if (nameLen > 0)
        li.name = Utf8ToWide(std::string(payload.begin() + 12, payload.begin() + 12 + nameLen));
    if (li.daysTotal > 0)
    {
        li.daysLeft = issue + li.daysTotal - TodayDays();
        li.expired = li.daysLeft < 0;
    }
    return li;
}

} // namespace lic
