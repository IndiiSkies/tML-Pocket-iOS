import Foundation
#if canImport(ImageIO)
import ImageIO
import CoreGraphics

enum PocketInventoryPNG {
    static let prefix="data:image/png;base64,"
    static func valid(_ data:Data)->Bool {
        guard data.count>=33,data.count<=128*1024,Array(data.prefix(16)) == [137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82] else{return false}
        let bytes=[UInt8](data.prefix(24))
        func dimension(_ offset:Int)->UInt32 { UInt32(bytes[offset])<<24|UInt32(bytes[offset+1])<<16|UInt32(bytes[offset+2])<<8|UInt32(bytes[offset+3]) }
        return (1...256).contains(dimension(16)) && (1...256).contains(dimension(20))
    }
    static func image(_ uri:String)throws->CGImage {
        guard uri.hasPrefix(prefix),uri.utf8.count<=prefix.utf8.count+(128*1024+2)/3*4,let data=Data(base64Encoded:String(uri.dropFirst(prefix.count))),valid(data),let source=CGImageSourceCreateWithData(data as CFData,nil),CGImageSourceGetCount(source)==1,let image=CGImageSourceCreateImageAtIndex(source,0,nil),image.width<=256,image.height<=256 else {throw PocketGameplayRenderError.corruptTexture("inventory PNG")}
        return image
    }
}
#endif
