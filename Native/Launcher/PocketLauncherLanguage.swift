import SwiftUI
import Translation

struct LauncherText {
    var translations: [String: String] = [:]

    static let selectionKey = "PocketLauncher.language"
    static let system = "system"
    private static let cachePrefix = "PocketLauncher.translations.v1."

    static func systemLanguage(in supported: [String]) -> String {
        guard let preference = Locale.preferredLanguages.first else { return "en" }
        let system = Locale.Language(identifier: preference)
        if system.languageCode?.identifier == "en" { return "en" }

        return supported.first { Locale.Language(identifier: $0).maximalIdentifier == system.maximalIdentifier }
            ?? supported.first {
                let candidate = Locale.Language(identifier: $0)
                return candidate.languageCode == system.languageCode &&
                    Locale.Language(identifier: candidate.maximalIdentifier).script ==
                    Locale.Language(identifier: system.maximalIdentifier).script
            }
            ?? "en"
    }

    static func cacheKey(_ language: String) -> String {
        cachePrefix + language
    }

    static func cachedSelection() -> Self {
        guard #available(iOS 18.0, *) else { return Self() }
        let selection = UserDefaults.standard.string(forKey: selectionKey) ?? system
        guard selection == system else { return cached(selection) }
        let cachedLanguages = UserDefaults.standard.dictionaryRepresentation().keys
            .filter { $0.hasPrefix(cachePrefix) }
            .map { String($0.dropFirst(cachePrefix.count)) }
            .sorted()
        return cached(systemLanguage(in: cachedLanguages))
    }

    static func cached(_ language: String) -> Self {
        Self(translations: UserDefaults.standard.dictionary(forKey: cacheKey(language)) as? [String: String] ?? [:])
    }

    func callAsFunction(_ english: String, value: String) -> String {
        let translated = self(english)
        let template = translated.contains("{value}") ? translated : english
        return template.replacingOccurrences(of: "{value}", with: value)
    }

    func callAsFunction(_ english: String) -> String {
        translations[english] ?? english
    }
}

private struct LauncherTextKey: EnvironmentKey {
    static let defaultValue = LauncherText()
}

extension EnvironmentValues {
    var launcherText: LauncherText {
        get { self[LauncherTextKey.self] }
        set { self[LauncherTextKey.self] = newValue }
    }
}

struct PocketLocalizedLauncher: View {
    let model: LauncherModel

    var body: some View {
        if #available(iOS 18.0, *) {
            PocketTranslationHost(model: model)
        } else {
            PocketLauncherView(model: model)
        }
    }
}

private struct PocketLanguageOptions {
    struct Choice: Identifiable {
        let id: String
        let name: String
    }

    var selection: Binding<String> = .constant("en")
    var choices: [Choice] = [.init(id: "en", name: "English")]
    var ready = false
    var translating = false
    var failed = false
    var retry: () -> Void = {}
}

private struct PocketLanguageOptionsKey: EnvironmentKey {
    static let defaultValue = PocketLanguageOptions()
}

private extension EnvironmentValues {
    var pocketLanguageOptions: PocketLanguageOptions {
        get { self[PocketLanguageOptionsKey.self] }
        set { self[PocketLanguageOptionsKey.self] = newValue }
    }
}

struct PocketLanguageSetting: View {
    @Environment(\.launcherText) private var launcherText
    @Environment(\.pocketLanguageOptions) private var options

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Picker(launcherText("Language"), selection: options.selection) {
                ForEach(options.choices) { choice in
                    Text(verbatim: choice.id == LauncherText.system ? launcherText("System") : choice.name).tag(choice.id)
                }
            }
            .disabled(!options.ready)
            .accessibilityIdentifier("appearance.language")

            if #available(iOS 18.0, *) {
                if options.translating {
                    ProgressView(launcherText("Preparing launcher translation…"))
                } else if options.failed {
                    Text(launcherText("Apple Translation could not prepare this language. English is used for any missing translations."))
                    Button(launcherText("Retry translation"), action: options.retry)
                }
            } else {
                Text(launcherText("Launcher translation requires iOS 18 or later."))
            }
        }
    }
}

@available(iOS 18.0, *)
private struct PocketTranslationHost: View {
    let model: LauncherModel
    @AppStorage(LauncherText.selectionKey) private var selection = LauncherText.system
    @Environment(\.scenePhase) private var scenePhase
    @State private var effectiveLanguage = "en"
    @State private var choices: [PocketLanguageOptions.Choice] = [
        .init(id: LauncherText.system, name: "System"), .init(id: "en", name: "English")
    ]
    @State private var ready = false
    @State private var translating = false
    @State private var failed = false
    @State private var strings = LauncherText()
    @State private var configuration: TranslationSession.Configuration?
    @State private var generation = UUID()

    private let english = Locale.Language(identifier: "en")

    var body: some View {
        PocketLauncherView(model: model)
            .environment(\.launcherText, strings)
            .environment(\.pocketLanguageOptions, .init(
                selection: $selection, choices: choices, ready: ready,
                translating: translating, failed: failed, retry: prepare))
            .task {
                guard !ready else { return }
                let availability = LanguageAvailability()
                var supported = [PocketLanguageOptions.Choice]()
                var seen = Set<String>()
                for language in await availability.supportedLanguages {
                    let id = language.minimalIdentifier
                    guard language.languageCode?.identifier != "en",
                          seen.insert(id).inserted,
                          await availability.status(from: english, to: language) != .unsupported else { continue }
                    let locale = Locale(identifier: id)
                    let name = locale.localizedString(forIdentifier: id) ?? id
                    supported.append(.init(id: id, name: name))
                }
                choices += supported.sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
                ready = true
                prepare()
            }
            .onChange(of: selection) { _ in prepare() }
            .onChange(of: scenePhase) { phase in
                if phase == .active, selection == LauncherText.system,
                   resolvedSelection != effectiveLanguage {
                    prepare()
                }
            }
            .translationTask(configuration) { [effectiveLanguage, generation] session in
                await translate(session, language: effectiveLanguage, generation: generation)
            }
    }

    private var resolvedSelection: String {
        selection == LauncherText.system
            ? LauncherText.systemLanguage(in: choices.map(\.id).filter { $0 != LauncherText.system })
            : selection
    }

    private func prepare() {
        guard ready else { return }
        generation = UUID()
        translating = false
        failed = false
        effectiveLanguage = resolvedSelection
        strings = LauncherText.cached(effectiveLanguage)
        guard effectiveLanguage != "en" else {
            configuration = nil
            return
        }
        guard choices.contains(where: { $0.id == effectiveLanguage }) else {
            configuration = nil
            selection = "en"
            return
        }
        guard pocketLauncherEnglish.contains(where: { strings.translations[$0] == nil }) else {
            configuration = nil
            return
        }

        translating = true
        let target = Locale.Language(identifier: effectiveLanguage)
        if configuration?.target == target {
            configuration?.invalidate()
        } else {
            configuration = TranslationSession.Configuration(source: english, target: target)
        }
    }

    private func translate(_ session: TranslationSession, language: String, generation request: UUID) async {
        guard generation == request, effectiveLanguage == language, translating,
              session.targetLanguage == Locale.Language(identifier: language) else { return }
        let missing = pocketLauncherEnglish.filter { strings.translations[$0] == nil }
        var translated = strings.translations
        do {
            for start in stride(from: 0, to: missing.count, by: 40) {
                let batch = missing[start..<min(start + 40, missing.count)].map {
                    TranslationSession.Request(sourceText: $0, clientIdentifier: $0)
                }
                let responses = try await session.translations(from: batch)
                guard !Task.isCancelled, generation == request, effectiveLanguage == language else { return }
                for response in responses {
                    if let key = response.clientIdentifier, !response.targetText.isEmpty {
                        translated[key] = response.targetText
                    }
                }
                UserDefaults.standard.set(translated, forKey: LauncherText.cacheKey(language))
            }
            strings = LauncherText(translations: translated)
            failed = missing.contains { translated[$0] == nil }
        } catch {
            guard !Task.isCancelled, generation == request, effectiveLanguage == language else { return }
            strings = LauncherText(translations: translated)
            failed = true
        }
        translating = false
    }
}
