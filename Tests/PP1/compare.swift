import AppKit

// Run in the player's LastGap output directory. Original files stay untouched.
let pp3 = CommandLine.arguments.contains("-pp3")
let pp2 = CommandLine.arguments.contains("-pp2")
let series = pp3 ? "PP3" : pp2 ? "PP2" : "PP1"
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
            let title = pp2 ? ["PP1-C · ohne Kontur","Alle Modelle","Selektive Kontur"][i] : pp3 ? ["PP1-C · scharf","Sanfte Unschärfe","Diorama-Vorschau"][i] : ["Ausgangsbild","Farbkorrektur","Farbkorrektur + Bloom"][i]
            label("\(key)    \(title)     /     \(size.0) × \(size.1)",x:x,top:top)
            frame.draw(in:NSRect(x:x,y:height-top-586,width:960,height:540))
        }
    }
    context.flushGraphics()
    NSGraphicsContext.restoreGraphicsState()
    try sheet.representation(using:.png,properties:[:])!.write(to:URL(fileURLWithPath:"\(series)-\(motif)-ABC.png"))
}

if pp2 {
    // All coordinates refer to the top left of the 720p source. No resampling.
    let width = 1296, height = 886
    let sheet = NSBitmapImageRep(bitmapDataPlanes:nil, pixelsWide:width, pixelsHigh:height,
        bitsPerSample:8, samplesPerPixel:4, hasAlpha:true, isPlanar:false,
        colorSpaceName:.deviceRGB, bytesPerRow:0, bitsPerPixel:0)!
    let context = NSGraphicsContext(bitmapImageRep:sheet)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = context
    context.imageInterpolation = .none
    NSColor(srgbRed:0.03, green:0.11, blue:0.13, alpha:1).setFill()
    NSRect(x:0,y:0,width:width,height:height).fill()
    func caption(_ text:String, _ x:Int, _ top:Int) {
        (text as NSString).draw(at:NSPoint(x:x,y:height-top-26),withAttributes:[
            .font:NSFont.systemFont(ofSize:19,weight:.semibold),
            .foregroundColor:NSColor(srgbRed:1,green:0.86,blue:0.59,alpha:1)])
    }
    caption("Die letzte Lücke    /    Angriff 470    ·    Originalpixel    /    A   Ohne Kontur      B   Alle Modelle      C   Selektiv",20,10)
    let subjects = [("Goblins",676,354),("Angreifer",464,346),("Palisade",652,320),("Pilzhaus",882,304)]
    for (row,subject) in subjects.enumerated() {
        let top = 96+row*196
        caption(subject.0,20,top+74)
        for size in sizes {
            let w = 132*size.0/1280, h = 120*size.0/1280
            let left = subject.1*size.0/1280-w/2, bottom = size.1-subject.2*size.0/1280-h/2
            for (col,key) in ["A","B","C"].enumerated() {
                let frame = try load(size,"Angriff-\(key)")
                let x = (size.0 == 1280 ? 160 : 654)+col*(w+12)
                if row == 0 { caption("\(key)  ·  \(size.1)p",x,52) }
                frame.draw(in:NSRect(x:x,y:height-top-(180+h)/2,width:w,height:h),
                    from:NSRect(x:left,y:bottom,width:w,height:h),operation:.copy,
                    fraction:1,respectFlipped:false,hints:nil)
            }
        }
    }
    context.flushGraphics()
    NSGraphicsContext.restoreGraphicsState()
    try sheet.representation(using:.png,properties:[:])!.write(to:URL(fileURLWithPath:"PP2-Details-ABC.png"))
}
