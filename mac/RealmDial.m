// RealmDial for macOS. Only the original app handles pointer and keyboard input.
#import <Cocoa/Cocoa.h>
#import <ApplicationServices/ApplicationServices.h>
#import <ImageIO/ImageIO.h>
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>
#import <dispatch/dispatch.h>
#import <math.h>
#import <stdio.h>
#import <string.h>

static NSArray<NSString *> *DefaultStages(void) {
    return @[@"炼气",@"筑基",@"金丹",@"元婴",@"化神",@"炼虚",@"合体",@"大乘",@"渡劫",@"真仙",@"道祖"];
}
static NSArray<NSString *> *Powers(void) {
    return @[@"Low",@"Medium",@"High",@"XHigh",@"Max",@"Ultra"];
}
static NSInteger StartForBand(NSInteger band, NSInteger count) {
    return (11 / count) * band + MIN(band, 11 % count);
}
static NSInteger NativeBand(NSInteger stage, NSInteger count) {
    NSInteger i = 0;
    while (i + 1 < count && StartForBand(i+1,count) <= stage) i++;
    return i;
}
// Allocate alternate portraits only inside the original native hit regions.
static NSInteger StageAt(double fraction, NSInteger count) {
    double scaled = MAX(0., MIN(1., fraction)) * (count-1);
    NSInteger band = (NSInteger)floor(scaled+.5);
    NSInteger start = StartForBand(band,count), n = StartForBand(band+1,count)-start;
    if (count == 6) {
        return start + (n>1 && (band==0 ? scaled>=.1575 : scaled>=band));
    }
    double lo=MAX(0.,band-.5), hi=MIN((double)count-1,band+.5);
    return start + MIN(n-1,(NSInteger)floor((scaled-lo)*n/(hi-lo)));
}
static CGFloat DotForStage(NSInteger stage,NSInteger count) {
    if (count==6) {
        static const CGFloat pos[]={0,.063,.15,.25,.35,.45,.55,.65,.75,.85,1};
        return pos[stage];
    }
    NSInteger b=NativeBand(stage,count), first=StartForBand(b,count);
    NSInteger n=StartForBand(b+1,count)-first;
    CGFloat lo=MAX(0.,b-.5), hi=MIN((double)count-1,b+.5);
    return (lo+(hi-lo)*(stage-first+.5)/n)/(count-1);
}
static NSInteger ParsePower(NSString *text) {
    if (!text.length || text.length>450) return -1;
    static NSRegularExpression *pattern;
    static NSArray<NSArray<NSString *> *> *names;
    static dispatch_once_t once;
    dispatch_once(&once, ^{
        NSString *lookup=@"^\\s*(?:GPT[\\s-]*)?6\\.3[\\s-]+Astra[\\s·,，:：-]+([^,，。]{1,22})[,，]\\s*(?:第\\s*([1-6])\\s*项[,，]\\s*共\\s*[67]\\s*项|([1-6])\\s+of\\s+[67])(?:[\\s。.，,]|$)";
        pattern=[NSRegularExpression regularExpressionWithPattern:lookup options:NSRegularExpressionCaseInsensitive error:NULL];
        names=@[@[@"轻度",@"低",@"轻量",@"light",@"low"],@[@"标准",@"中",@"中等",@"medium",@"standard"],
                @[@"深度",@"高",@"extended",@"high"],@[@"极高",@"超高",@"xhigh",@"extra high",@"extra-high"],
                @[@"max",@"最高"],@[@"ultra"]];
    });
    NSTextCheckingResult *r=[pattern firstMatchInString:text options:0 range:NSMakeRange(0,text.length)];
    if (!r) return -1;
    NSRange num=[r rangeAtIndex:2];
    if (num.location==NSNotFound) num=[r rangeAtIndex:3];
    if (num.location==NSNotFound) return -1;
    NSInteger b=[text substringWithRange:num].integerValue-1;
    NSString *level=[[[text substringWithRange:[r rangeAtIndex:1]] lowercaseString]
                     stringByTrimmingCharactersInSet:NSCharacterSet.whitespaceAndNewlineCharacterSet];
    return b>=0 && b<6 && [names[b] containsObject:level] ? b : -1;
}

@interface RDTheme : NSObject
@property(copy) NSString *name;
@property(copy) NSArray<NSString *> *stages;
@property(copy) NSArray<NSImage *> *images;
@property(strong) NSImage *icon;
@end
@implementation RDTheme
@end

// No remote assets, script execution or bundle loading. A theme may reference one sibling PNG.
static NSData *LocalFile(NSURL *url, NSUInteger limit) {
    if (!url.isFileURL || (url.host.length && ![url.host isEqualToString:@"localhost"])) return nil;
    NSDictionary *info=[NSFileManager.defaultManager attributesOfItemAtPath:url.path error:NULL];
    if (![info[NSFileType] isEqualToString:NSFileTypeRegular] || [info[NSFileSize] unsignedLongLongValue]>limit) return nil;
    NSData *d=[NSData dataWithContentsOfURL:url options:0 error:NULL];
    return d.length && d.length<=limit ? d : nil;
}
static BOOL LabelOK(id text, NSUInteger length) {
    return [text isKindOfClass:NSString.class] && [text length]<=length &&
           [text stringByTrimmingCharactersInSet:NSCharacterSet.whitespaceAndNewlineCharacterSet].length &&
           ![text containsString:@"&"] &&
           [text rangeOfCharacterFromSet:NSCharacterSet.controlCharacterSet].location==NSNotFound;
}
static RDTheme *LoadTheme(NSURL *jsonURL) {
    NSURL *sheet=[NSBundle.mainBundle URLForResource:@"cultivation" withExtension:@"png"];
    NSString *name=@"灵狐修仙";
    NSArray *stages=DefaultStages();
    if (jsonURL) {
        NSData *data=LocalFile(jsonURL,16*1024);
        if (!data) return nil;
        NSDictionary *obj=[NSJSONSerialization JSONObjectWithData:data options:0 error:NULL];
        if (![obj isKindOfClass:NSDictionary.class] || obj.count!=3) return nil;
        name=obj[@"name"]; stages=obj[@"stages"];
        NSString *image=obj[@"image"];
        if (!LabelOK(name,32) || ![stages isKindOfClass:NSArray.class] || stages.count!=11) return nil;
        for (id x in stages) if (!LabelOK(x,8)) return nil;
        if (!LabelOK(image,100) || ![image.pathExtension.lowercaseString isEqualToString:@"png"] ||
            ![image.lastPathComponent isEqualToString:image] || [image containsString:@"\\"] ||
            [image containsString:@":"]) return nil;
        sheet=[jsonURL.URLByDeletingLastPathComponent URLByAppendingPathComponent:image];
    }
    NSData *data=LocalFile(sheet,16*1024*1024);
    if (!data) return nil;
    CGImageSourceRef src=CGImageSourceCreateWithData((__bridge CFDataRef)data,NULL);
    if (!src) return nil;
    BOOL valid=CGImageSourceGetCount(src)==1 && CGImageSourceGetType(src) &&
               CFEqual(CGImageSourceGetType(src),CFSTR("public.png"));
    NSDictionary *props=valid?CFBridgingRelease(CGImageSourceCopyPropertiesAtIndex(src,0,NULL)):nil;
    NSInteger w=[props[(__bridge NSString *)kCGImagePropertyPixelWidth] integerValue];
    NSInteger h=[props[(__bridge NSString *)kCGImagePropertyPixelHeight] integerValue];
    if (w<512||h<384||w>4096||h>3072||w<h||3*w>5*h) valid=NO;
    CGImageRef atlas=valid?CGImageSourceCreateImageAtIndex(src,0,NULL):NULL;
    CFRelease(src);
    if (!atlas) return nil;
    NSMutableArray *images=[NSMutableArray arrayWithCapacity:12];
    NSInteger tiles=jsonURL?11:12;
    for (NSInteger i=0;i<tiles;i++) {
        CGRect region=CGRectMake(floor((i%4)*w/4.),floor((i/4)*h/3.),w/4,h/3);
        CGImageRef tile=CGImageCreateWithImageInRect(atlas,region);
        if (!tile) break;
        [images addObject:[[NSImage alloc] initWithCGImage:tile size:NSZeroSize]];
        CGImageRelease(tile);
    }
    CGImageRelease(atlas);
    if (images.count!=(NSUInteger)tiles) return nil;
    NSImage *icon=jsonURL?nil:images.lastObject;
    if (icon) [images removeLastObject];
    RDTheme *theme=[RDTheme new];theme.images=images;theme.stages=stages;theme.name=name;
    theme.icon=icon;
    return theme;
}

@interface RDRail : NSObject
@property NSRect rect; // AppKit screen points, lower-left origin.
@property NSInteger band;
@property NSInteger count;
@property CGFloat inset;
@property(copy) NSString *label;
@end
@implementation RDRail
@end

static id RDAttribute(AXUIElementRef element, CFStringRef attr) {
    CFTypeRef result=NULL;
    if (!element || AXUIElementCopyAttributeValue(element,attr,&result)!=kAXErrorSuccess) return nil;
    return CFBridgingRelease(result);
}
static NSString *ShortAttribute(AXUIElementRef element, CFStringRef attr) {
    NSString *s=RDAttribute(element,attr);
    return [s isKindOfClass:NSString.class] && s.length<451 ? s : @"";
}
static BOOL RDBox(AXUIElementRef node, CGFloat primaryTop, NSRect *result) {
    id p=RDAttribute(node,kAXPositionAttribute), s=RDAttribute(node,kAXSizeAttribute);
    if (!p||!s || CFGetTypeID((__bridge CFTypeRef)p)!=AXValueGetTypeID() ||
        CFGetTypeID((__bridge CFTypeRef)s)!=AXValueGetTypeID()) return NO;
    CGPoint pos; CGSize size;
    if (!AXValueGetValue((__bridge AXValueRef)p,kAXValueCGPointType,&pos) ||
        !AXValueGetValue((__bridge AXValueRef)s,kAXValueCGSizeType,&size))return NO;
    if (!isfinite(pos.x)||!isfinite(pos.y)||!isfinite(size.width)||!isfinite(size.height) ||
        size.height<12||size.height>85||size.width<size.height*4.5||size.width>size.height*21||
        size.width<116||size.width>720) return NO;
    *result=NSMakeRect(pos.x,primaryTop-pos.y-size.height,size.width,size.height);
    return YES;
}
static RDRail *Recognize(AXUIElementRef node,BOOL zcode,CGFloat top) {
    NSString *role=ShortAttribute(node,kAXRoleAttribute);
    BOOL slider=[role isEqualToString:@"AXSlider"];
    if (!(slider || (!zcode&&[role isEqualToString:@"AXMenuItem"])))return nil;
    NSNumber *enabled=RDAttribute(node,kAXEnabledAttribute);
    if ([enabled isKindOfClass:NSNumber.class] && !enabled.boolValue) return nil;
    NSRect rect;
    if (!RDBox(node,top,&rect))return nil;
    NSString *title=ShortAttribute(node,kAXTitleAttribute);
    NSString *desc=ShortAttribute(node,kAXDescriptionAttribute);
    RDRail *rail=[RDRail new];rail.rect=rect;
    if (zcode) {
        NSArray *keys=@[@"思考强度",@"Effort",@"Reasoning effort"];
        if (![keys containsObject:title] && ![keys containsObject:desc])return nil;
        NSNumber *low=RDAttribute(node,kAXMinValueAttribute),*high=RDAttribute(node,kAXMaxValueAttribute);
        NSNumber *current=RDAttribute(node,kAXValueAttribute);
        if (![low isKindOfClass:NSNumber.class] || ![high isKindOfClass:NSNumber.class] ||
            ![current isKindOfClass:NSNumber.class] || low.doubleValue!=0 || high.doubleValue!=high.integerValue ||
            high.integerValue<1 || high.integerValue>8 || current.doubleValue!=current.integerValue ||
            current.integerValue<0 || current.integerValue>high.integerValue) return nil;
        rail.count=high.integerValue+1;rail.band=current.integerValue;
        NSString *v=ShortAttribute(node,kAXValueDescriptionAttribute);
        NSArray *allowed=@[@"开启",@"关闭",@"极低",@"低",@"中",@"高",@"极高",@"最高",@"极致",
                           @"on",@"off",@"minimal",@"low",@"medium",@"high",@"xhigh",@"max",@"ultra"];
        rail.label=[allowed containsObject:v.lowercaseString]?v:
            [NSString stringWithFormat:@"%ld / %ld",(long)rail.band+1,(long)rail.count];
        rail.inset=rect.size.height*14/32;
    }else{
        NSArray *names=@[@"强度",@"思考强度",@"Power",@"Reasoning effort"];
        if (![names containsObject:title] && ![names containsObject:desc])return nil;
        NSInteger band=ParsePower(ShortAttribute(node,kAXHelpAttribute));
        if (band<0)band=ParsePower(desc);
        if (band<0)band=ParsePower(ShortAttribute(node,kAXValueDescriptionAttribute));
        if (band<0)band=ParsePower(title);
        if (band<0)return nil;
        rail.count=6;rail.band=band;rail.label=Powers()[band];rail.inset=rect.size.height*13/28;
    }
    return rail;
}
// Only examine roles, geometry and labels of the slider/menu itself. No chat text is read.
static RDRail *Walk(id start, BOOL zcode, CGFloat top, pid_t pid) {
    id obj=start;
    for (int depth=0;obj && depth<5;depth++) {
        if (CFGetTypeID((__bridge CFTypeRef)obj)!=AXUIElementGetTypeID()) return nil;
        AXUIElementRef node=(__bridge AXUIElementRef)obj;
        pid_t actual=0;
        if (AXUIElementGetPid(node,&actual)!=kAXErrorSuccess || actual!=pid)return nil;
        RDRail *rail=Recognize(node,zcode,top);
        if (rail) return rail;
        NSString *role=ShortAttribute(node,kAXRoleAttribute);
        if ([role isEqualToString:@"AXTextArea"] || [role isEqualToString:@"AXTextField"] ||
            [role isEqualToString:@"AXWebArea"] || [role isEqualToString:@"AXWindow"]) break;
        obj=RDAttribute(node,kAXParentAttribute);
    }
    return nil;
}
static RDRail *FindRail(pid_t pid, BOOL zcode, NSPoint cursor, NSRect last, CGFloat top) {
    AXUIElementRef app=AXUIElementCreateApplication(pid);
    if (!app)return nil;
    AXUIElementSetMessagingTimeout(app,.10);
    NSPoint points[]={cursor,NSMakePoint(NSMidX(last),NSMidY(last))};
    RDRail *result=nil;
    int n=NSIsEmptyRect(last)?1:2;
    for (int i=0;i<n && !result;i++) {
        AXUIElementRef hit=NULL;
        if (AXUIElementCopyElementAtPosition(app,points[i].x,top-points[i].y,&hit)==kAXErrorSuccess && hit) {
            result=Walk((__bridge id)hit,zcode,top,pid);
            if (result && !NSPointInRect(points[i],result.rect))result=nil;
            CFRelease(hit);
        }
    }
    if (!result)result=Walk(RDAttribute(app,kAXFocusedUIElementAttribute),zcode,top,pid);
    CFRelease(app);
    return result;
}

static NSColor *RDInk(unsigned hex, CGFloat alpha) {
    return [NSColor colorWithSRGBRed:(hex>>16)/255. green:((hex>>8)&255)/255. blue:(hex&255)/255. alpha:alpha];
}
static void RDText(NSString *str, NSRect area, CGFloat size, BOOL bold, NSTextAlignment alignment,NSColor *color) {
    NSMutableParagraphStyle *style=[NSMutableParagraphStyle new];style.alignment=alignment;
    style.lineBreakMode=NSLineBreakByTruncatingTail;
    NSFont *font=[NSFont systemFontOfSize:size weight:bold?NSFontWeightSemibold:NSFontWeightMedium];
    [str drawInRect:area withAttributes:@{NSFontAttributeName:font,NSForegroundColorAttributeName:color,
                                        NSParagraphStyleAttributeName:style}];
}

@interface RDCanvas : NSView
@property(strong) RDTheme *theme;
@property(strong) RDRail *rail;
@property NSInteger stage;
@property BOOL expanded;
@property BOOL dragging;
@property BOOL zcode;
@property BOOL jade;
@end
@implementation RDCanvas
- (BOOL)isFlipped { return YES; }
- (BOOL)isOpaque { return NO; }
- (void)drawRect:(NSRect)dirty {
    RDRail *r=self.rail;
    if (!r || !self.theme)return;
    NSRect b=self.bounds;
    CGFloat w=NSWidth(b), h=NSHeight(b), k=w/288., barH=NSHeight(r.rect);
    CGFloat y=h-barH/2, start=r.inset, range=w-2*start;
    CGFloat fraction=self.dragging?DotForStage(self.stage,r.count):r.band/(r.count-1.);
    CGFloat x=start+range*fraction;
    NSInteger target=NativeBand(self.stage,r.count);
    NSString *caption=r.label;
    if (self.dragging && target!=r.band)
        caption=self.zcode?[NSString stringWithFormat:@"%ld / %ld",(long)target+1,(long)r.count]:Powers()[target];
    CGFloat accentH=MAX(5.,7*k);
    NSColor *accent=self.jade?RDInk(0x91efd0,1):RDInk(0xffd88e,1);
    NSImage *art=self.theme.images[self.stage];
    [NSGraphicsContext saveGraphicsState];
    NSBezierPath *frame=[NSBezierPath bezierPathWithRoundedRect:NSInsetRect(b,.5,.5)
                                                  xRadius:MIN(12*k,h/2) yRadius:MIN(12*k,h/2)];
    [frame addClip];
    NSGradient *base=[[NSGradient alloc] initWithStartingColor:RDInk(self.jade?0x14302d:0x251c1a,1)
                                                   endingColor:RDInk(0x0f0d13,1)];
    [base drawInRect:b angle:90];
    if (self.expanded) {
        CGFloat side=MIN(w-8*k,h-barH-36*k);
        NSRect portrait=NSMakeRect((w-side)/2,35*k,side,side);
        [art drawInRect:portrait fromRect:NSZeroRect operation:NSCompositingOperationSourceOver
              fraction:1 respectFlipped:YES hints:nil];
        NSGradient *fade=[[NSGradient alloc] initWithStartingColor:RDInk(0x0f0d13,0) endingColor:RDInk(0x0f0d13,1)];
        [fade drawInRect:NSMakeRect(0,NSMaxY(portrait)-22*k,w,23*k) angle:90];
        NSString *step=[NSString stringWithFormat:@"%02ld / 11",(long)self.stage+1];
        RDText(step,NSMakeRect(12*k,11*k,65*k,21*k),12*k,NO,NSTextAlignmentLeft,RDInk(0xede0c8,1));
        NSString *name=self.theme.stages[self.stage];
        CGFloat pts=MIN(21.,124./MAX(1.,(CGFloat)name.length));
        RDText(name,NSMakeRect(77*k,(20-pts*.65)*k,134*k,32*k),pts*k,YES,NSTextAlignmentCenter,accent);
        RDText(caption,NSMakeRect(w-77*k,11*k,65*k,21*k),12*k,YES,NSTextAlignmentRight,accent);
    }
    [RDInk(0x39303a,1) setFill];
    [[NSBezierPath bezierPathWithRoundedRect:NSMakeRect(start,y-accentH/2,range,accentH) xRadius:4 yRadius:4] fill];
    if (x>start) {
        NSGradient *fill=[[NSGradient alloc] initWithStartingColor:RDInk(0x69b6f7,1) endingColor:accent];
        [fill drawInRect:NSMakeRect(start,y-accentH/2,x-start,accentH) angle:0];
    }
    for(NSInteger i=0;i<11;i++){
        CGFloat dx=start+range*DotForStage(i,r.count), dy=y;
        CGFloat z=k*(i==self.stage?3.5:2.1);
        NSBezierPath *mark=[NSBezierPath bezierPath];
        [mark moveToPoint:NSMakePoint(dx-z,dy)];[mark lineToPoint:NSMakePoint(dx,dy-z)];
        [mark lineToPoint:NSMakePoint(dx+z,dy)];[mark lineToPoint:NSMakePoint(dx,dy+z)];
        [mark closePath];[(i<=self.stage?RDInk(0xfff9e9,1):RDInk(0x938370,1)) setFill];[mark fill];
    }
    CGFloat d=MIN(2*r.inset-1,barH-2);
    NSRect face=NSMakeRect(x-d/2,y-d/2,d,d);
    NSBezierPath *orb=[NSBezierPath bezierPathWithOvalInRect:face];
    [NSGraphicsContext saveGraphicsState];
    [orb addClip];
    [art drawInRect:NSInsetRect(face,-d*.18,-d*.18) fromRect:NSZeroRect
          operation:NSCompositingOperationSourceOver fraction:1 respectFlipped:YES hints:nil];
    [NSGraphicsContext restoreGraphicsState];
    [accent setStroke];orb.lineWidth=1.4;[orb stroke];
    [[accent colorWithAlphaComponent:.5] setStroke];[frame stroke];
    [NSGraphicsContext restoreGraphicsState];
}
@end

@interface RDPanel : NSPanel
@end
@implementation RDPanel
- (BOOL)canBecomeKeyWindow { return NO; }
- (BOOL)canBecomeMainWindow { return NO; }
@end

@interface RDController : NSObject <NSApplicationDelegate,NSMenuDelegate> {
    NSInteger _remembered[10][9];
    NSInteger _pending;
    BOOL _paused,_busy,_pressed,_trusted;
    pid_t _owner;
    NSUInteger _generation;
    NSTimeInterval _nextProbe,_checkTrust;
}
@property(strong) RDPanel *panel;
@property(strong) RDCanvas *canvas;
@property(strong) NSStatusItem *item;
@property(strong) NSTimer *timer;
@property(strong) NSMenuItem *trustItem;
@property(strong) NSMenuItem *pauseItem;
@property(strong) NSMenuItem *paletteItem;
@property(strong) NSMenuItem *themeItem;
@end
@implementation RDController
- (NSMenuItem *)entry:(NSString *)title action:(SEL)action {
    NSMenuItem *item=[[NSMenuItem alloc] initWithTitle:title action:action keyEquivalent:@""];
    item.target=self;
    [self.item.menu addItem:item];
    return item;
}
- (void)applicationDidFinishLaunching:(NSNotification *)notification {
    _pending=-1;
    for (NSInteger n=2;n<=9;n++)
        for (NSInteger i=0;i<n;i++)_remembered[n][i]=StartForBand(i,n);
    self.panel=[[RDPanel alloc] initWithContentRect:NSMakeRect(0,0,288,30)
        styleMask:NSWindowStyleMaskBorderless|NSWindowStyleMaskNonactivatingPanel
        backing:NSBackingStoreBuffered defer:NO];
    self.panel.releasedWhenClosed=NO;self.panel.opaque=NO;self.panel.hasShadow=NO;
    self.panel.backgroundColor=NSColor.clearColor;self.panel.ignoresMouseEvents=YES;
    self.panel.hidesOnDeactivate=NO;self.panel.level=NSPopUpMenuWindowLevel+1;
    self.panel.collectionBehavior=NSWindowCollectionBehaviorCanJoinAllSpaces |
        NSWindowCollectionBehaviorFullScreenAuxiliary | NSWindowCollectionBehaviorIgnoresCycle |
        NSWindowCollectionBehaviorTransient;
    self.canvas=[[RDCanvas alloc] initWithFrame:NSMakeRect(0,0,288,30)];
    self.canvas.theme=LoadTheme(nil);
    if (!self.canvas.theme){[NSApp terminate:nil];return;}
    self.canvas.jade=[NSUserDefaults.standardUserDefaults boolForKey:@"jade"];
    self.panel.contentView=self.canvas;
    self.item=[NSStatusBar.systemStatusBar statusItemWithLength:NSVariableStatusItemLength];
    NSImage *icon=[self.canvas.theme.icon copy];
    icon.size=NSMakeSize(18,18);
    self.item.button.image=icon;
    self.item.button.imagePosition=NSImageLeading;
    NSApp.applicationIconImage=self.canvas.theme.icon;
    self.item.menu=[NSMenu new];self.item.menu.delegate=self;
    self.trustItem=[self entry:@"授权辅助功能…" action:@selector(request:)];
    [self.item.menu addItem:NSMenuItem.separatorItem];
    self.pauseItem=[self entry:@"暂停显示" action:@selector(pause:)];
    [self entry:@"重新识别滑杆" action:@selector(refresh:)];
    [self.item.menu addItem:NSMenuItem.separatorItem];
    self.themeItem=[self entry:@"主题" action:NULL];
    self.paletteItem=[self entry:@"切换配色" action:@selector(palette:)];
    [self entry:@"载入主题 JSON…" action:@selector(importTheme:)];
    [self entry:@"恢复内置修仙主题" action:@selector(reset:)];
    [self.item.menu addItem:NSMenuItem.separatorItem];
    [self entry:@"退出 RealmDial" action:@selector(quit:)];
    [self updateTrust];
    self.timer=[NSTimer scheduledTimerWithTimeInterval:.05 target:self selector:@selector(tick:) userInfo:nil repeats:YES];
    self.timer.tolerance=.012;
}
- (void)updateTrust {
    _trusted=AXIsProcessTrusted();
    self.item.button.title=_paused?@"境 Ⅱ":(_trusted?@"境":@"境 !");
    self.item.button.toolTip=_trusted?@"RealmDial":@"点按菜单，在「辅助功能」中允许 RealmDial";
    self.trustItem.title=_trusted?@"辅助功能已授权":@"允许辅助功能以显示滑杆…";
    self.trustItem.action=_trusted?(SEL)0:@selector(request:);
}
- (void)menuWillOpen:(NSMenu *)menu {
    [self updateTrust];[self refresh:nil];
    self.themeItem.title=[@"主题 · " stringByAppendingString:self.canvas.theme.name];
    self.pauseItem.title=_paused?@"恢复显示":@"暂停显示";
    self.paletteItem.title=self.canvas.jade?@"切换为玄金":@"切换为玉青";
}
- (void)quit:(id)sender {[self.timer invalidate];[NSApp terminate:nil];}
- (void)request:(id)sender {
    NSDictionary *options=@{(__bridge NSString *)kAXTrustedCheckOptionPrompt:@YES};
    AXIsProcessTrustedWithOptions((__bridge CFDictionaryRef)options);
    _checkTrust=0;
}
- (void)pause:(id)sender {_paused=!_paused; [self updateTrust];[self refresh:nil];}
- (void)palette:(id)sender {
    self.canvas.jade=!self.canvas.jade;
    [NSUserDefaults.standardUserDefaults setBool:self.canvas.jade forKey:@"jade"];
    [self refresh:nil];
}
- (void)reset:(id)sender { self.canvas.theme=LoadTheme(nil)?:self.canvas.theme;[self refresh:nil]; }
- (void)importTheme:(id)sender {
    NSOpenPanel *p=NSOpenPanel.openPanel;
    p.allowedContentTypes=@[UTTypeJSON];p.canChooseDirectories=NO;p.allowsMultipleSelection=NO;
    if ([p runModal]!=NSModalResponseOK)return;
    RDTheme *theme=LoadTheme(p.URL);
    if (!theme){
        NSAlert *alert=[NSAlert new];alert.messageText=@"未能载入主题";
        alert.informativeText=@"请检查主题名称、11 个境界名称以及同目录下的 4 × 3 PNG 图集。";
        [alert runModal];return;
    }
    self.canvas.theme=theme;[self refresh:nil];
}
- (void)hide {
    if (self.panel.isVisible)[self.panel orderOut:nil];
    self.canvas.rail=nil;_pending=-1;_pressed=NO;
}
- (void)refresh:(id)sender {
    _generation++;_nextProbe=0;[self hide];
}
- (void)display:(RDRail *)rail mouse:(NSPoint)p {
    BOOL over=NSPointInRect(p,rail.rect);
    BOOL down=(NSEvent.pressedMouseButtons & 1)!=0;
    if (self.canvas.rail && self.canvas.rail.count!=rail.count) { _pressed=NO; _pending=-1; }
    if (over && down)_pressed=YES;
    if (_pressed && down) {
        double f=(p.x-NSMinX(rail.rect)-rail.inset)/(rail.rect.size.width-2*rail.inset);
        _pending=StageAt(f,rail.count);
    }
    if (!down){
        if (_pressed && over) {
            double f=(p.x-NSMinX(rail.rect)-rail.inset)/(rail.rect.size.width-2*rail.inset);
            _pending=StageAt(f,rail.count);
        }
        _pressed=NO;
        if (_pending>=0 && NativeBand(_pending,rail.count)==rail.band){
            _remembered[rail.count][rail.band]=_pending;_pending=-1;
        }else if (_pending>=0)_pending=-1;
    }
    NSInteger index=(_pressed&&_pending>=0)?_pending:_remembered[rail.count][rail.band];
    NSRect frame=rail.rect;
    if (over||_pressed) {
        NSRect big=frame;big.size.height=frame.size.width*248/288;
        for(NSScreen *screen in NSScreen.screens)
            if(NSContainsRect(screen.visibleFrame,big)){frame=big;break;}
    }
    self.canvas.rail=rail;self.canvas.expanded=frame.size.height>rail.rect.size.height;
    self.canvas.stage=index;
    self.canvas.dragging=_pressed;
    if(!NSEqualRects(frame,self.panel.frame))[self.panel setFrame:frame display:NO];
    if(!self.panel.isVisible)[self.panel orderFrontRegardless];
    self.canvas.needsDisplay=YES;
}
- (void)tick:(NSTimer *)timer {
    NSTimeInterval now=NSProcessInfo.processInfo.systemUptime;
    if(now>=_checkTrust){[self updateTrust];_checkTrust=now+2;}
    if (_paused||!_trusted){[self hide];return;}
    NSRunningApplication *app=NSWorkspace.sharedWorkspace.frontmostApplication;
    NSString *bundle=app.bundleIdentifier.lowercaseString?:@"";
    BOOL zcode=[app.localizedName.lowercaseString isEqualToString:@"zcode"] &&
               [app.executableURL.lastPathComponent.lowercaseString isEqualToString:@"zcode"];
    BOOL openAI=[@[@"com.openai.codex",@"com.openai.chat",@"com.openai.chatgpt"] containsObject:bundle];
    pid_t pid=app.processIdentifier;
    if(pid!=_owner){[self refresh:nil];_owner=pid;}
    if(!pid||(!openAI&&!zcode)||!NSScreen.screens.count){[self hide];return;}
    self.canvas.zcode=zcode;
    // Update preview between reads, but commit only from the adapter callback.
    RDRail *previous=self.canvas.rail;
    BOOL down=(NSEvent.pressedMouseButtons & 1)!=0;
    if (previous && down && (_pressed || NSPointInRect(NSEvent.mouseLocation,previous.rect))) {
        [self display:previous mouse:NSEvent.mouseLocation];
        _nextProbe=0;
    } else if (_pressed && !down) {
        _nextProbe=0;
    }
    if(_busy||now<_nextProbe)return;
    _busy=YES;
    _nextProbe=now+(self.canvas.rail ? ((NSEvent.pressedMouseButtons & 1)?.045:.125):.23);
    NSPoint cursor=NSEvent.mouseLocation;
    NSRect last=self.canvas.rail?self.canvas.rail.rect:NSZeroRect;
    CGFloat top=NSMaxY(NSScreen.screens.firstObject.frame);
    NSUInteger stamp=_generation;
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED,0),^{
        @autoreleasepool{
            RDRail *result=FindRail(pid,zcode,cursor,last,top);
            dispatch_async(dispatch_get_main_queue(),^{
                self->_busy=NO;
                if(stamp!=self->_generation || self->_paused || !self->_trusted ||
                   NSWorkspace.sharedWorkspace.frontmostApplication.processIdentifier!=pid ||
                   NSProcessInfo.processInfo.systemUptime-now>.55 || !result) {
                    [self hide];return;
                }
                [self display:result mouse:NSEvent.mouseLocation];
            });
        }
    });
}
@end

static int SelfTest(void) {
    RDTheme *builtIn=LoadTheme(nil);
    if (builtIn.images.count!=11 || !builtIn.icon)return 1;
    NSArray *labels=@[@"轻度",@"标准",@"深度",@"极高",@"Max",@"Ultra"];
    for (NSInteger i=0;i<6;i++) {
        NSString *cn=[NSString stringWithFormat:@"GPT-6.3 Astra %@，第 %ld 项，共 6 项。",labels[i],(long)i+1];
        NSString *en=[NSString stringWithFormat:@"6.3 Astra %@, %ld of 7.",Powers()[i],(long)i+1];
        if (ParsePower(cn)!=i || ParsePower(en)!=i)return 2;
    }
    if(ParsePower(@"GPT-6.2 Astra Ultra, 6 of 6.")!=-1 || ParsePower(@"GPT-6.3 Astra 标准，第 4 项，共 6 项。")!=-1)return 3;
    for(NSInteger n=2;n<=9;n++)for(NSInteger i=0;i<11;i++){
        CGFloat f=DotForStage(i,n);
        if(StageAt(f,n)!=i||NativeBand(i,n)!=(NSInteger)floor(f*(n-1)+.5))return 4;
    }
    puts("PASS: macOS theme atlas, native labels, negative cases and 88 stage positions");
    return 0;
}
int main(int argc,const char *argv[]) {
    @autoreleasepool{
        if(argc==2 && !strcmp(argv[1],"--self-test"))return SelfTest();
        NSApplication *app=NSApplication.sharedApplication;
        __attribute__((objc_precise_lifetime)) RDController *controller=[RDController new];
        app.delegate=controller;
        [app run];
        return 0;
    }
}
