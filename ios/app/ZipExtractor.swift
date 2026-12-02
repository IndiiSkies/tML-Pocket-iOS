import Compression
import Foundation

/// Minimal ZIP archive extractor using Apple's built-in Compression framework (raw DEFLATE + STORE).
/// Supports standard tModLoader and Terraria Content ZIP archives without external dependencies.
enum ZipExtractor {
    enum ZipError: LocalizedError {
        case invalidArchive(String)
        case unsupportedCompression(UInt16, String)
        case decompressionFailed(String)

        var errorDescription: String? {
            switch self {
            case .invalidArchive(let detail): return "Invalid ZIP archive: \(detail)"
            case .unsupportedCompression(let method, let entry): return "Unsupported ZIP compression (\(method)) for \(entry)"
            case .decompressionFailed(let entry): return "Failed to decompress ZIP entry: \(entry)"
            }
        }
    }

    static func extract(zipURL: URL, to destinationDir: URL, progress: ((Int, Int) -> Void)? = nil) throws {
        let data = try Data(contentsOf: zipURL, options: .mappedIfSafe)
        let fm = FileManager.default
        try fm.createDirectory(at: destinationDir, withIntermediateDirectories: true)

        guard let eocdOffset = findEndOfCentralDirectory(in: data) else {
            throw ZipError.invalidArchive("End of central directory record not found")
        }

        let totalEntries = Int(readUInt16(data, eocdOffset + 10))
        let cdOffset = Int(readUInt32(data, eocdOffset + 16))

        var cursor = cdOffset
        var extracted = 0
        let canonicalRoot = destinationDir.standardizedFileURL.path + "/"

        for _ in 0..<totalEntries {
            guard cursor + 46 <= data.count, readUInt32(data, cursor) == 0x02014b50 else {
                throw ZipError.invalidArchive("Corrupt central directory entry at offset \(cursor)")
            }

            let method = readUInt16(data, cursor + 10)
            let compSize = Int(readUInt32(data, cursor + 20))
            let uncompSize = Int(readUInt32(data, cursor + 24))
            let nameLen = Int(readUInt16(data, cursor + 28))
            let extraLen = Int(readUInt16(data, cursor + 30))
            let commentLen = Int(readUInt16(data, cursor + 32))
            let localHeaderOffset = Int(readUInt32(data, cursor + 42))

            let nameStart = cursor + 46
            guard nameStart + nameLen <= data.count else {
                throw ZipError.invalidArchive("Truncated entry name")
            }
            let rawName = String(data: data[nameStart..<(nameStart + nameLen)], encoding: .utf8) ?? ""
            cursor = nameStart + nameLen + extraLen + commentLen

            // Reject absolute paths and path traversal.
            let cleanName = rawName.replacingOccurrences(of: "\\", with: "/")
            if cleanName.isEmpty || cleanName.hasPrefix("/") || cleanName.contains("..") {
                continue
            }

            let outURL = destinationDir.appendingPathComponent(cleanName).standardizedFileURL
            guard outURL.path.hasPrefix(canonicalRoot) || outURL.path == destinationDir.standardizedFileURL.path else {
                continue
            }

            if cleanName.hasSuffix("/") {
                try fm.createDirectory(at: outURL, withIntermediateDirectories: true)
                extracted += 1
                progress?(extracted, totalEntries)
                continue
            }

            guard localHeaderOffset + 30 <= data.count, readUInt32(data, localHeaderOffset) == 0x04034b50 else {
                throw ZipError.invalidArchive("Missing local header for \(cleanName)")
            }
            let localNameLen = Int(readUInt16(data, localHeaderOffset + 26))
            let localExtraLen = Int(readUInt16(data, localHeaderOffset + 28))
            let dataStart = localHeaderOffset + 30 + localNameLen + localExtraLen
            let dataEnd = dataStart + compSize
            guard dataEnd <= data.count else {
                throw ZipError.invalidArchive("Truncated payload for \(cleanName)")
            }

            try fm.createDirectory(at: outURL.deletingLastPathComponent(), withIntermediateDirectories: true)

            let payload: Data
            if method == 0 {
                payload = data[dataStart..<dataEnd]
            } else if method == 8 {
                if uncompSize == 0 {
                    payload = Data()
                } else {
                    payload = try inflateRaw(data[dataStart..<dataEnd], expectedSize: uncompSize, entry: cleanName)
                }
            } else {
                throw ZipError.unsupportedCompression(method, cleanName)
            }

            try payload.write(to: outURL, options: .atomic)
            extracted += 1
            if extracted % 25 == 0 || extracted == totalEntries {
                progress?(extracted, totalEntries)
            }
        }
    }

    private static func inflateRaw(_ slice: Data, expectedSize: Int, entry: String) throws -> Data {
        var output = Data(count: expectedSize)
        let decodedCount: Int = slice.withUnsafeBytes { srcRaw in
            output.withUnsafeMutableBytes { dstRaw in
                guard let srcPtr = srcRaw.bindMemory(to: UInt8.self).baseAddress,
                      let dstPtr = dstRaw.bindMemory(to: UInt8.self).baseAddress else {
                    return 0
                }
                return compression_decode_buffer(
                    dstPtr,
                    expectedSize,
                    srcPtr,
                    slice.count,
                    nil,
                    COMPRESSION_ZLIB
                )
            }
        }
        guard decodedCount == expectedSize else {
            throw ZipError.decompressionFailed("\(entry) (decoded \(decodedCount) of \(expectedSize))")
        }
        return output
    }

    private static func findEndOfCentralDirectory(in data: Data) -> Int? {
        let minOffset = max(0, data.count - 65557)
        var i = data.count - 22
        while i >= minOffset {
            if readUInt32(data, i) == 0x06054b50 {
                return i
            }
            i -= 1
        }
        return nil
    }

    private static func readUInt16(_ data: Data, _ offset: Int) -> UInt16 {
        UInt16(data[offset]) | (UInt16(data[offset + 1]) << 8)
    }

    private static func readUInt32(_ data: Data, _ offset: Int) -> UInt32 {
        UInt32(data[offset])
            | (UInt32(data[offset + 1]) << 8)
            | (UInt32(data[offset + 2]) << 16)
            | (UInt32(data[offset + 3]) << 24)
    }
}
