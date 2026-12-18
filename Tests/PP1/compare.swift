import AppKit

// Run in the player's LastGap output directory. Original files stay untouched.
let pp3 = CommandLine.arguments.contains("-pp3")
let series = pp3 ? "PP3" : "PP1"
let sizes = [(1280,720),(1920,1080)]
func load(_ size: (Int,Int), _ name: String) throws -> NSBitmapImageRep {
    let path = "\(series)-\(size.0)x\(size.1)-\(name).png"
    let bytes = try Data(contentsOf: URL(fileURLWithPath:path))
    guard let image = NSBitmapImageRep(data:bytes),
          image.pixelsWide == size.0 && image.pixelsHigh == size.1 else { fatalError(path) }
    return image
}

for (motif,tick) in [("Planung",0),("Angriff",470)] {
    let width = 2944, height = 1316
    let sheet = NSBitmapImageRep(bitmapDataPlanes:nil, pixelsWide:width, pixelsHigh:height,
        bitsPerSample:8, samplesPerPixel:4, hasAlpha:true, isPlanar:false,
        colorSpaceName:.deviceRGB, bytesPerRow:0, bitsPerPixel:0)!
    let context = NSGraphicsContext(bitmapImageRep:sheet)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = context
    context.imageInterpolation = .high
    NSColor(srgbRed:0.03, green:0.11, blue:0.13, alpha:1).setFill()
    NSRect(x:0,y:0,width:width,height:height).fill()
    func label(_ text:String, x:Int, top:Int, size:CGFloat=23) {
        (text as NSString).draw(at:NSPoint(x:x,y:height-top-34),withAttributes:[
            .font:NSFont.systemFont(ofSize:size,weight:.semibold),
            .foregroundColor:NSColor(srgbRed:1,green:0.86,blue:0.59,alpha:1)])
    }
    label("Die letzte Lücke    /    \(motif)    ·    Schritt \(tick)    ·    Mauer    ·    Startwert 758",x:16,top:20,size:30)
    for (row,size) in sizes.enumerated() {
        let top = 72+row*610
        for (i,key) in ["A","B","C"].enumerated() {
            let frame = try load(size,"\(motif)-\(key)")
            let x = 16+i*976
            let title = pp3 ? ["PP1-C · scharf","Sanfte Unschärfe","Diorama-Vorschau"][i] : ["Ausgangsbild","Farbkorrektur","Farbkorrektur + Bloom"][i]
            label("\(key)    \(title)     /     \(size.0) × \(size.1)",x:x,top:top)
            frame.draw(in:NSRect(x:x,y:height-top-586,width:960,height:540))
        }
    }
    context.flushGraphics()
    NSGraphicsContext.restoreGraphicsState()
    try sheet.representation(using:.png,properties:[:])!.write(to:URL(fileURLWithPath:"\(series)-\(motif)-ABC.png"))
}
