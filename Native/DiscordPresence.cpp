#define DISCORDPP_IMPLEMENTATION
#include "discordpp.h"
#include <Security/Security.h>
#include <cstdio>
#include <cstdint>
#include <optional>
#include <string>

namespace {
constexpr uint64_t applicationId = 1582450647926702193ULL;
enum State { SignedOut, Connecting, Connected, Failed, PublishingFailed };
std::optional<discordpp::Client> client;
State state = SignedOut;
uint64_t generation = 0;
bool transportStarted = false;

CFMutableDictionaryRef credentialQuery()
{
    auto query = CFDictionaryCreateMutable(nullptr, 0, &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
    CFDictionarySetValue(query, kSecClass, kSecClassGenericPassword);
    CFDictionarySetValue(query, kSecAttrService, CFSTR("com.ral.tmlpocketios.discord"));
    CFDictionarySetValue(query, kSecAttrAccount, CFSTR("1582450647926702193"));
    return query;
}

std::string readCredential()
{
    auto query = credentialQuery();
    CFDictionarySetValue(query, kSecReturnData, kCFBooleanTrue);
    CFTypeRef result = nullptr;
    auto status = SecItemCopyMatching(query, &result);
    CFRelease(query);
    if (status != errSecSuccess || !result) return {};
    auto data = static_cast<CFDataRef>(result);
    std::string token(reinterpret_cast<const char*>(CFDataGetBytePtr(data)), CFDataGetLength(data));
    CFRelease(result);
    return token;
}

void saveCredential(const std::string& token)
{
    if (token.empty()) return;
    auto query = credentialQuery();
    auto data = CFDataCreate(nullptr, reinterpret_cast<const UInt8*>(token.data()), token.size());
    const void* keys[] = { kSecValueData };
    const void* values[] = { data };
    auto attributes = CFDictionaryCreate(nullptr, keys, values, 1,
        &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
    auto status = SecItemUpdate(query, attributes);
    if (status == errSecItemNotFound)
    {
        CFDictionarySetValue(query, kSecValueData, data);
        CFDictionarySetValue(query, kSecAttrAccessible, kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly);
        status = SecItemAdd(query, nullptr);
    }
    if (status != errSecSuccess) std::fprintf(stderr, "Discord Keychain status: %d\n", int(status));
    CFRelease(attributes);
    CFRelease(data);
    CFRelease(query);
}

void fail(const char* operation, const discordpp::ClientResult& result)
{
    std::fprintf(stderr, "Discord %s failed: type=%d http=%d code=%d\n",
        operation, int(result.Type()), int(result.Status()), result.ErrorCode());
    ++generation;
    transportStarted = false;
    state = Failed;
    if (client) client->Disconnect();
}

uint64_t beginConnection()
{
    if (!client) client.emplace();
    auto attempt = ++generation;
    transportStarted = false;
    state = Connecting;
    client->SetApplicationId(applicationId);
    using Status = discordpp::Client::Status;
    client->SetStatusChangedCallback([attempt](Status status, auto error, auto detail) {
        if (attempt != generation || !transportStarted) return;
        if (status == Status::Ready) state = Connected;
        else if (status == Status::Reconnecting) state = Connecting;
        else if (status == Status::Disconnected)
        {
            std::fprintf(stderr, "Discord disconnected: error=%d detail=%d\n", int(error), detail);
            state = Failed;
        }
    });
    return attempt;
}

auto acceptToken(uint64_t attempt)
{
    return [attempt](auto result, auto access, auto refresh, auto tokenType, auto, auto) {
        if (attempt != generation) return;
        if (!result.Successful()) { fail("token exchange", result); return; }
        saveCredential(refresh);
        client->UpdateToken(tokenType, std::move(access), [attempt](auto result) {
            if (attempt != generation) return;
            if (!result.Successful()) { fail("token update", result); return; }
            transportStarted = true;
            client->Connect();
        });
    };
}
}

extern "C" bool ral_discord_restore()
{
    auto token = readCredential();
    if (token.empty()) return false;
    auto attempt = beginConnection();
    client->RefreshToken(applicationId, token, acceptToken(attempt));
    return true;
}

extern "C" void ral_discord_connect()
{
    if (state == Connecting || state == Connected || state == PublishingFailed) return;
    auto attempt = beginConnection();
    auto verifier = client->CreateAuthorizationCodeVerifier();
    discordpp::AuthorizationArgs args;
    args.SetClientId(applicationId);
    args.SetScopes(discordpp::Client::GetDefaultPresenceScopes());
    args.SetCodeChallenge(verifier.Challenge());
    client->Authorize(args, [attempt, secret = verifier.Verifier()](auto result, auto code, auto redirect) {
        if (attempt != generation) return;
        if (!result.Successful()) { fail("authorization", result); return; }
        client->GetToken(applicationId, code, secret, redirect, acceptToken(attempt));
    });
}

extern "C" void ral_discord_disconnect(int forget)
{
    if (forget)
    {
        auto query = credentialQuery();
        SecItemDelete(query);
        CFRelease(query);
    }
    transportStarted = false;
    ++generation;
    state = SignedOut;
    if (!client) return;
    client->AbortAuthorize();
    if (client->GetStatus() == discordpp::Client::Status::Ready) client->ClearRichPresence();
    client->Disconnect();
}

extern "C" int ral_discord_tick()
{
    if (client) discordpp::RunCallbacks();
    return state;
}

extern "C" void ral_discord_publish(const char* details, const char* mods, uint64_t start)
{
    if (!client || client->GetStatus() != discordpp::Client::Status::Ready) return;
    discordpp::Activity activity;
    activity.SetType(discordpp::ActivityTypes::Playing);
    activity.SetDetails(std::string(details));
    activity.SetState(std::string(mods));
    discordpp::ActivityTimestamps timestamps;
    timestamps.SetStart(start);
    activity.SetTimestamps(timestamps);
    auto attempt = generation;
    client->UpdateRichPresence(activity, [attempt](auto result) {
        if (attempt != generation) return;
        if (!result.Successful())
            std::fprintf(stderr, "Discord presence rejected: type=%d http=%d code=%d\n",
                int(result.Type()), int(result.Status()), result.ErrorCode());
        state = result.Successful() ? Connected : PublishingFailed;
    });
}

extern "C" void ral_discord_clear()
{
    if (client && client->GetStatus() == discordpp::Client::Status::Ready)
        client->ClearRichPresence();
}
