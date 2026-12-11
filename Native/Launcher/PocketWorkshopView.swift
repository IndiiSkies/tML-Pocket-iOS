import SwiftUI

struct PocketWorkshopItem: Decodable, Identifiable {
    let id: String
    let title: String
    let description: String
    let previewUrl: String
    let subscriptions: UInt64
    let tags: [String]
    let keyValues: [String:String]
    let dependencyIds: [String]?
    let source: String?
    let available: Bool?
    let modVersion: String?
    let loaderVersion: String?
    var countText: String { "\(subscriptions) " + (source == "sgkoi" ? "historical downloads" : "subscribers") }
    var website: URL? {
        if source == "sgkoi" {
            var url=URLComponents(string:"https://mirror.sgkoi.dev/t1/");url?.queryItems=[URLQueryItem(name:"name",value:keyValues["name"] ?? "")];return url?.url
        }
        return URL(string:"https://steamcommunity.com/sharedfiles/filedetails/?id=\(id)")
    }
    var preview: URL? {
        guard let url = URL(string: previewUrl), url.scheme == "https", let host = url.host,
              host == "mirror.sgkoi.dev" || host == "steamusercontent.com" || host.hasSuffix(".steamusercontent.com") || host == "steamuserimages-a.akamaihd.net" else { return nil }
        return url
    }
}
struct PocketWorkshopState: Decodable {
    var items: [PocketWorkshopItem]?
    var total: Int?
    var page: Int?
    var detail: PocketWorkshopItem?
    var loading: Bool?
    var downloading: Bool?
    var progress: Int?
    var message: String?
    var error: String?
}

// Native presentation of upstream NativeWorkshopCatalog: three-column catalog,
// source sort/tag filters, details, dependency choice and download state.
struct PocketWorkshopView: View {
    @ObservedObject var model: LauncherModel
    @State private var source = "automatic"
    @State private var side = ""
    @State private var search = ""
    @State private var sort = "popular"
    @State private var days = 90
    @State private var category = ""
    @State private var version = ""
    @State private var language = ""
    @State private var selected: PocketWorkshopItem?
    @State private var activeQuery: [String:Any] = [:]
    @State private var filters = true
    private var state: PocketWorkshopState { (try? JSONDecoder().decode(PocketWorkshopState.self, from: Data(model.state.workshop.utf8))) ?? PocketWorkshopState() }
    private var mirror: Bool { source == "sgkoi" || source == "automatic" && model.selected?.legacy == true }
    private var shownSorts: [(String,String)] { mirror ? [("popular","Historical downloads"),("name","Name"),("updated","Last saved update")] : sorts }
    private var loading: Bool { state.loading == true }
    private var downloading: Bool { state.downloading == true }
    private let sorts = [("popular","Most popular"),("highestRated","Highest rated"),("newest","Newest"),("updated","Recently updated"),("subscriptions","Total subscribers"),("playtimeTrend","Recent playtime"),("averagePlaytimeTrend","Average recent playtime"),("totalPlaytime","Total playtime"),("averagePlaytime","Average playtime"),("sessionsTrend","Recent sessions"),("totalSessions","Total sessions")]
    private let categories = ["New Content","Utilities","Library","Translation","Quality of Life","Gameplay Tweaks","Audio Tweaks","Visual Tweaks","Custom World Gen"]
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Text("tModLoader mods").font(.headline)
                Spacer()
                Button { filters.toggle() } label: { Label("Filters",systemImage:"line.3.horizontal.decrease.circle") }
            }
            Picker("Source",selection:$source) { Text("Automatic").tag("automatic");Text("SGKoi · Terraria 1.3 archive").tag("sgkoi");Text("Steam Workshop").tag("steam") }.pickerStyle(.menu).accessibilityIdentifier("mods.source")
            Text(mirror ? "SGKoi archive · Terraria 1.3 · historical downloads (all time)" : "Steam Workshop").font(.caption).foregroundStyle(.secondary)
            Text("Install into \(model.selected?.title ?? "the selected game") · tModLoader \(model.state.workshopLoader)").font(.caption).foregroundStyle(.secondary)
            HStack {
                Image(systemName:"magnifyingglass")
                TextField("Search mods",text:$search).autocorrectionDisabled().onSubmit { query() }.accessibilityIdentifier("workshop.search")
                Button("Search") { query() }.disabled(loading).accessibilityIdentifier("workshop.submit")
                if loading { ProgressView() }
            }.padding(12).background(.quaternary,in:RoundedRectangle(cornerRadius:6))
            if filters {
                LazyVGrid(columns:[GridItem(.adaptive(minimum:180))],alignment:.leading,spacing:8) {
                    Picker("Sort",selection:$sort) { ForEach(shownSorts,id:\.0) { Text($0.1).tag($0.0) } }
                    if mirror {
                        Picker("Side",selection:$side) { Text("All sides").tag("");ForEach(["Both","Client","Server","NoSync"],id:\.self) { Text($0).tag($0) } }
                    } else {
                    Picker("Period",selection:$days) { Text("Today").tag(1); Text("1 week").tag(7); Text("30 days").tag(30); Text("3 months").tag(90); Text("6 months").tag(180); Text("1 year").tag(365); Text("All time").tag(0) }
                    Picker("Category",selection:$category) { Text("All categories").tag(""); ForEach(categories,id:\.self) { Text($0).tag($0) } }
                    Picker("Terraria version",selection:$version) { Text("All versions").tag(""); ForEach(["1.3","1.4.3","1.4.4","1.4.4-Transitive"],id:\.self) { Text($0).tag($0) } }
                    Picker("Language",selection:$language) { Text("All languages").tag(""); ForEach(["English","German","Italian","French","Spanish","Russian","Chinese","Portuguese","Polish"],id:\.self) { Text($0).tag($0) } }
                    }
                    Button("Apply filters") { query() }.disabled(loading)
                }.pickerStyle(.menu)
            }
            if let error=state.error,!error.isEmpty {
                VStack(alignment:.leading,spacing:8) {
                    Label("Mod browser request failed",systemImage:"exclamationmark.triangle").fontWeight(.semibold)
                    Text(error).textSelection(.enabled)
                    Button("Retry") { if let item=selected { model.send("workshopDetails",id:item.id) } else { query() } }
                }.padding(12).background(Color.red.opacity(0.12),in:RoundedRectangle(cornerRadius:6)).accessibilityIdentifier("workshop.error")
            }
            if downloading || !(state.message ?? "").isEmpty {
                VStack(alignment:.leading,spacing:8) {
                    Text(state.message ?? "Downloading…").textSelection(.enabled)
                    if downloading {
                        if let percent=state.progress,percent>=0 { ProgressView(value:Double(percent),total:100) } else { ProgressView() }
                        Button("Cancel download",role:.cancel) { model.send("workshopCancel") }
                    }
                }.padding(12).background(.quaternary,in:RoundedRectangle(cornerRadius:6))
            }
            if let item=selected {
                detail(state.detail?.id == item.id ? state.detail! : item)
            } else {
                HStack {
                    Text("\(state.total ?? 0) results").font(.caption).foregroundStyle(.secondary)
                    Spacer()
                    if loading { Button("Cancel") { model.send("workshopCancel") } }
                }
                LazyVGrid(columns:Array(repeating:GridItem(.flexible(),alignment:.top),count:3),alignment:.leading,spacing:12) {
                    ForEach(state.items ?? []) { item in
                        Button {
                            selected=item;model.send("workshopDetails",id:item.id)
                        } label: {
                            VStack(alignment:.leading,spacing:8) {
                                image(item).frame(height:120).frame(maxWidth:.infinity).clipped()
                                Text(item.title).fontWeight(.semibold).lineLimit(2).frame(maxWidth:.infinity,alignment:.leading)
                                if let version=item.modVersion { Text("v\(version) · tModLoader \(item.loaderVersion ?? "unknown")").font(.caption2).foregroundStyle(.secondary) }
                                if item.available == false { Text("Archived file unavailable").font(.caption).foregroundStyle(.secondary) }
                                Text(item.description).lineLimit(3).font(.caption).foregroundStyle(.secondary)
                                Text(item.countText).font(.caption2).foregroundStyle(.secondary)
                            }.padding(12).frame(maxWidth:.infinity,alignment:.leading).background(.quaternary,in:RoundedRectangle(cornerRadius:6))
                        }.buttonStyle(.plain).accessibilityIdentifier("workshop.item.\(item.id)")
                    }
                }
                if !loading && (state.items ?? []).isEmpty { Text("No mods found. Try another search or version filter.").padding(.vertical,20) }
                if (state.items?.count ?? 0) < (state.total ?? 0) {
                    Button(loading ? "Loading…" : "Load more") { query(page:(state.page ?? 1)+1) }.disabled(loading).accessibilityIdentifier("workshop.more")
                }
            }
        }
        .task(id:model.state.selectedID) { selected=nil;activeQuery=[:];source="automatic";version="";query() }
        .onChange(of:source) { value in selected=nil;sort="popular";if value == "steam" {version=""};query() }
        .onChange(of:version) { value in if value == "1.3" { source="sgkoi" } }
    }
    @ViewBuilder private func image(_ item:PocketWorkshopItem)->some View {
        AsyncImage(url:item.preview) { phase in
            if let image=phase.image { image.resizable().scaledToFit() }
            else { Image(systemName:"puzzlepiece.extension").resizable().scaledToFit().padding(32).foregroundStyle(.secondary) }
        }
    }
    private func detail(_ item:PocketWorkshopItem)->some View {
        VStack(alignment:.leading,spacing:14) {
            Button { selected=nil } label: { Label("Back to results",systemImage:"chevron.left") }
            HStack(alignment:.top,spacing:16) {
                image(item).frame(width:120,height:120)
                VStack(alignment:.leading,spacing:8) {
                    Text(item.title).font(.title2).fontWeight(.semibold)
                    if let version=item.modVersion { Text("v\(version) · tModLoader \(item.loaderVersion ?? "unknown")").font(.caption) }
                    Text(item.tags.joined(separator:" · ")).font(.caption).foregroundStyle(.secondary)
                    Text(item.countText).font(.caption)
                }
            }
            Text(item.description).textSelection(.enabled)
            if let refs=item.keyValues["modreferences"],!refs.isEmpty { Text("Required mods: \(refs)").font(.caption) }
            if let ids=item.dependencyIds,!ids.isEmpty { Text("\(ids.count) dependencies").font(.caption) }
            if item.available == false { Text("This archive entry has no downloadable .tmod file.").foregroundStyle(.secondary) }
            Text("Packages are checked against the selected loader before installation. Some Workshop items require Steam access; errors are shown here. Enable installed mods in the game's Mods menu.").font(.caption).foregroundStyle(.secondary)
            HStack {
                Menu("Download and install") {
                    Button("Include required dependencies") { model.send("workshopDownload",id:item.id,value:"dependencies") }
                    Button("Only this mod") { model.send("workshopDownload",id:item.id) }
                }.disabled(downloading || loading || model.selected?.prepared != true || item.available == false).accessibilityIdentifier("workshop.download")
                if let url=item.website { Link(item.source == "sgkoi" ? "View archive" : "View on Steam",destination:url) }
            }
        }.padding(16).background(.quaternary,in:RoundedRectangle(cornerRadius:6))
    }
    private func query(page:Int=1) {
        var params:[String:Any]
        if page>1 { params=activeQuery }
        else {
            selected=nil
            params=["source":mirror ? "sgkoi" : "steam","search":search.trimmingCharacters(in:.whitespacesAndNewlines),"sort":mirror && !["popular","name","updated"].contains(sort) ? "popular" : sort,"days":days,"side":side]
            if !category.isEmpty { params["category"]=category };if !version.isEmpty { params["version"]=version };if !language.isEmpty { params["language"]=language }
            activeQuery=params
        }
        params["page"]=page
        if let data=try? JSONSerialization.data(withJSONObject:params),let json=String(data:data,encoding:.utf8) { model.send("workshopQuery",value:json) }
    }
}
