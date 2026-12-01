using System.Text;

namespace AMRTechHub.Data
{
    internal static class CatalogSeedData
    {
        private static readonly (string Type, string Brand, string Model)[] Devices =
        {
            ("Phone", "Apple", "iPhone 18 Pro Max"), ("Phone", "Apple", "iPhone 18 Pro"), ("Phone", "Apple", "iPhone Duo (Foldable)"),
            ("Phone", "Apple", "iPhone 17 Pro Max"), ("Phone", "Apple", "iPhone 17 Pro"), ("Phone", "Apple", "iPhone 17"), ("Phone", "Apple", "iPhone 17e"),
            ("Phone", "Apple", "iPhone 16 Pro Max"), ("Phone", "Apple", "iPhone 16 Pro"), ("Phone", "Apple", "iPhone 16 Plus"), ("Phone", "Apple", "iPhone 16"), ("Phone", "Apple", "iPhone 16e"),
            ("Phone", "Apple", "iPhone 15 Pro Max"), ("Phone", "Apple", "iPhone 15 Pro"), ("Phone", "Apple", "iPhone 15 Plus"), ("Phone", "Apple", "iPhone 15"),
            ("Phone", "Apple", "iPhone 14 Pro Max"), ("Phone", "Apple", "iPhone 14 Pro"), ("Phone", "Apple", "iPhone 14 Plus"), ("Phone", "Apple", "iPhone 14"),
            ("Phone", "Apple", "iPhone 13 Pro Max"), ("Phone", "Apple", "iPhone 13 Pro"), ("Phone", "Apple", "iPhone 13"), ("Phone", "Apple", "iPhone 13 mini"),
            ("Phone", "Apple", "iPhone 12 Pro Max"), ("Phone", "Apple", "iPhone 12 Pro"), ("Phone", "Apple", "iPhone 12"), ("Phone", "Apple", "iPhone 12 mini"),
            ("Phone", "Apple", "iPhone 11 Pro Max"), ("Phone", "Apple", "iPhone 11 Pro"), ("Phone", "Apple", "iPhone 11"),
            ("Phone", "Apple", "iPhone XS Max"), ("Phone", "Apple", "iPhone XS"), ("Phone", "Apple", "iPhone XR"), ("Phone", "Apple", "iPhone X"),
            ("Phone", "Apple", "iPhone 8 Plus"), ("Phone", "Apple", "iPhone 8"), ("Phone", "Apple", "iPhone 7 Plus"), ("Phone", "Apple", "iPhone 7"),
            ("Phone", "Apple", "iPhone SE (3rd Gen)"), ("Phone", "Apple", "iPhone SE (2nd Gen)"),

            ("Phone", "Samsung", "Galaxy S26 Ultra"), ("Phone", "Samsung", "Galaxy S26+"), ("Phone", "Samsung", "Galaxy S26"), ("Phone", "Samsung", "Galaxy S26 FE"),
            ("Phone", "Samsung", "Galaxy S25 Ultra"), ("Phone", "Samsung", "Galaxy S25+"), ("Phone", "Samsung", "Galaxy S25"), ("Phone", "Samsung", "Galaxy S25 FE"),
            ("Phone", "Samsung", "Galaxy S24 Ultra"), ("Phone", "Samsung", "Galaxy S24+"), ("Phone", "Samsung", "Galaxy S24"), ("Phone", "Samsung", "Galaxy S24 FE"),
            ("Phone", "Samsung", "Galaxy S23 Ultra"), ("Phone", "Samsung", "Galaxy S23+"), ("Phone", "Samsung", "Galaxy S23"), ("Phone", "Samsung", "Galaxy S23 FE"),
            ("Phone", "Samsung", "Galaxy S21 FE 5G"), ("Phone", "Samsung", "Galaxy S21 Ultra 5G"), ("Phone", "Samsung", "Galaxy S21+ 5G"), ("Phone", "Samsung", "Galaxy S21 5G"),
            ("Phone", "Samsung", "Galaxy S20 FE 5G"), ("Phone", "Samsung", "Galaxy S20 Ultra"), ("Phone", "Samsung", "Galaxy S20"),
            ("Phone", "Samsung", "Galaxy Note 20 Ultra"), ("Phone", "Samsung", "Galaxy Note 20"), ("Phone", "Samsung", "Galaxy Note 10+"), ("Phone", "Samsung", "Galaxy Note 10 Lite"), ("Phone", "Samsung", "Galaxy Note 9"),
            ("Phone", "Samsung", "Galaxy Z Fold 8"), ("Phone", "Samsung", "Galaxy Z Flip 8"), ("Phone", "Samsung", "Galaxy Z Fold 7"), ("Phone", "Samsung", "Galaxy Z Flip 7"),
            ("Phone", "Samsung", "Galaxy Z Fold 6"), ("Phone", "Samsung", "Galaxy Z Flip 6"), ("Phone", "Samsung", "Galaxy Z Fold 5"), ("Phone", "Samsung", "Galaxy Z Flip 5"),
            ("Phone", "Samsung", "Galaxy Z Fold 4"), ("Phone", "Samsung", "Galaxy Z Flip 4"), ("Phone", "Samsung", "Galaxy Z Fold 3"), ("Phone", "Samsung", "Galaxy Z Flip 3"),
            ("Phone", "Samsung", "Galaxy A56 5G"), ("Phone", "Samsung", "Galaxy A36 5G"), ("Phone", "Samsung", "Galaxy A26 5G"), ("Phone", "Samsung", "Galaxy A16 5G"), ("Phone", "Samsung", "Galaxy A16"),
            ("Phone", "Samsung", "Galaxy A06 5G"), ("Phone", "Samsung", "Galaxy A06"), ("Phone", "Samsung", "Galaxy A05s"), ("Phone", "Samsung", "Galaxy A05"),
            ("Phone", "Samsung", "Galaxy A55 5G"), ("Phone", "Samsung", "Galaxy A35 5G"), ("Phone", "Samsung", "Galaxy A25 5G"), ("Phone", "Samsung", "Galaxy A24"),
            ("Phone", "Samsung", "Galaxy A17 5G"), ("Phone", "Samsung", "Galaxy A15 5G"), ("Phone", "Samsung", "Galaxy A14 5G"), ("Phone", "Samsung", "Galaxy A14"),
            ("Phone", "Samsung", "Galaxy A13"), ("Phone", "Samsung", "Galaxy A12"), ("Phone", "Samsung", "Galaxy A04s"), ("Phone", "Samsung", "Galaxy A04"), ("Phone", "Samsung", "Galaxy A04e"),
            ("Phone", "Samsung", "Galaxy A73 5G"), ("Phone", "Samsung", "Galaxy A53 5G"), ("Phone", "Samsung", "Galaxy A52s 5G"), ("Phone", "Samsung", "Galaxy A52 5G"), ("Phone", "Samsung", "Galaxy A52"),
            ("Phone", "Samsung", "Galaxy A32 5G"), ("Phone", "Samsung", "Galaxy A22"), ("Phone", "Samsung", "Galaxy A21s"), ("Phone", "Samsung", "Galaxy A03s"), ("Phone", "Samsung", "Galaxy A03"), ("Phone", "Samsung", "Galaxy A02s"),
            ("Phone", "Samsung", "Galaxy M35 5G"), ("Phone", "Samsung", "Galaxy M15 5G"), ("Phone", "Samsung", "Galaxy M14 5G"), ("Phone", "Samsung", "Galaxy M13"), ("Phone", "Samsung", "Galaxy M33 5G"),

            ("Phone", "Xiaomi", "17 Ultra"), ("Phone", "Xiaomi", "17 Pro Max"), ("Phone", "Xiaomi", "15 Ultra"), ("Phone", "Xiaomi", "15"), ("Phone", "Xiaomi", "15T Pro"), ("Phone", "Xiaomi", "15T"),
            ("Phone", "Xiaomi", "14 Ultra"), ("Phone", "Xiaomi", "14T Pro"), ("Phone", "Xiaomi", "14T"), ("Phone", "Xiaomi", "14"),
            ("Phone", "Xiaomi", "13T Pro"), ("Phone", "Xiaomi", "13T"), ("Phone", "Xiaomi", "13 Lite"), ("Phone", "Xiaomi", "12T Pro"), ("Phone", "Xiaomi", "12"),
            ("Phone", "Xiaomi", "11T Pro"), ("Phone", "Xiaomi", "11 Lite 5G NE"), ("Phone", "Xiaomi", "Mi 11"), ("Phone", "Xiaomi", "Mi 11 Ultra"), ("Phone", "Xiaomi", "Mi 10T Pro"), ("Phone", "Xiaomi", "Mi 9"), ("Phone", "Xiaomi", "Mi A3"),

            ("Phone", "Redmi", "Note 14 Pro+ 5G"), ("Phone", "Redmi", "Note 14 Pro 5G"), ("Phone", "Redmi", "Note 14 5G"), ("Phone", "Redmi", "Note 14"),
            ("Phone", "Redmi", "Note 13 Pro+ 5G"), ("Phone", "Redmi", "Note 13 Pro"), ("Phone", "Redmi", "Note 13 5G"), ("Phone", "Redmi", "Note 13"),
            ("Phone", "Redmi", "Note 12 Pro"), ("Phone", "Redmi", "Note 12"), ("Phone", "Redmi", "Note 12S"), ("Phone", "Redmi", "Note 11"), ("Phone", "Redmi", "Note 11S"), ("Phone", "Redmi", "Note 10 Pro"),
            ("Phone", "Redmi", "15C"), ("Phone", "Redmi", "14C"), ("Phone", "Redmi", "13C"), ("Phone", "Redmi", "12C"), ("Phone", "Redmi", "10C"),
            ("Phone", "Redmi", "9A"), ("Phone", "Redmi", "9C"), ("Phone", "Redmi", "A3"), ("Phone", "Redmi", "A5"),

            ("Phone", "POCO", "X8s"), ("Phone", "POCO", "X7 Pro"), ("Phone", "POCO", "X7"), ("Phone", "POCO", "X6 Pro 5G"), ("Phone", "POCO", "X6"),
            ("Phone", "POCO", "F7 Pro"), ("Phone", "POCO", "F6 Pro"), ("Phone", "POCO", "F6"), ("Phone", "POCO", "F5"), ("Phone", "POCO", "F4 GT"),
            ("Phone", "POCO", "M7 Pro"), ("Phone", "POCO", "M6 Pro"), ("Phone", "POCO", "M6"), ("Phone", "POCO", "M5"), ("Phone", "POCO", "C75"), ("Phone", "POCO", "C65"), ("Phone", "POCO", "C61"),

            ("Phone", "OPPO", "Find X9 Ultra"), ("Phone", "OPPO", "Find X8 Ultra"), ("Phone", "OPPO", "Find X8 Pro"), ("Phone", "OPPO", "Find X8"), ("Phone", "OPPO", "Find X7 Ultra"), ("Phone", "OPPO", "Find N5"),
            ("Phone", "OPPO", "Reno14 Pro 5G"), ("Phone", "OPPO", "Reno14 5G"), ("Phone", "OPPO", "Reno13 Pro 5G"), ("Phone", "OPPO", "Reno13 5G"),
            ("Phone", "OPPO", "Reno12 Pro 5G"), ("Phone", "OPPO", "Reno12 5G"), ("Phone", "OPPO", "Reno11 Pro 5G"), ("Phone", "OPPO", "Reno11 5G"),
            ("Phone", "OPPO", "Reno10 Pro+ 5G"), ("Phone", "OPPO", "Reno10 5G"), ("Phone", "OPPO", "Reno8 T"),
            ("Phone", "OPPO", "A5 Pro 5G"), ("Phone", "OPPO", "A5"), ("Phone", "OPPO", "A5x"), ("Phone", "OPPO", "A3 Pro"), ("Phone", "OPPO", "A79 5G"), ("Phone", "OPPO", "A78"), ("Phone", "OPPO", "A60"), ("Phone", "OPPO", "A58"), ("Phone", "OPPO", "A57"), ("Phone", "OPPO", "A17"), ("Phone", "OPPO", "A16"), ("Phone", "OPPO", "A15"), ("Phone", "OPPO", "A7 Pro 5G"),

            ("Phone", "vivo", "X500"), ("Phone", "vivo", "X300 Pro"), ("Phone", "vivo", "X200 Pro"), ("Phone", "vivo", "X200"), ("Phone", "vivo", "X100 Pro"), ("Phone", "vivo", "X100"),
            ("Phone", "vivo", "V40 Pro 5G"), ("Phone", "vivo", "V40 5G"), ("Phone", "vivo", "V30 Pro 5G"), ("Phone", "vivo", "V30"), ("Phone", "vivo", "V29 5G"), ("Phone", "vivo", "V27e"), ("Phone", "vivo", "V25"),
            ("Phone", "vivo", "Y39 5G"), ("Phone", "vivo", "Y29 5G"), ("Phone", "vivo", "Y28"), ("Phone", "vivo", "Y27"), ("Phone", "vivo", "Y22"), ("Phone", "vivo", "Y17s"), ("Phone", "vivo", "Y16"), ("Phone", "vivo", "Y02t"), ("Phone", "vivo", "S1 Pro"),

            ("Phone", "realme", "GT 7 Pro"), ("Phone", "realme", "GT 6T"), ("Phone", "realme", "GT 6"), ("Phone", "realme", "GT 20 Pro"),
            ("Phone", "realme", "14 Pro+ 5G"), ("Phone", "realme", "14 Pro 5G"), ("Phone", "realme", "14 5G"), ("Phone", "realme", "13 Pro+ 5G"), ("Phone", "realme", "13 Pro 5G"), ("Phone", "realme", "13 5G"),
            ("Phone", "realme", "12 Pro+ 5G"), ("Phone", "realme", "12 Pro 5G"), ("Phone", "realme", "12 5G"), ("Phone", "realme", "11 Pro+"),
            ("Phone", "realme", "C75"), ("Phone", "realme", "C67"), ("Phone", "realme", "C65"), ("Phone", "realme", "C61"), ("Phone", "realme", "C55"), ("Phone", "realme", "C53"), ("Phone", "realme", "C33"),

            ("Phone", "HONOR", "Magic8 Pro"), ("Phone", "HONOR", "Magic7 Pro 5G"), ("Phone", "HONOR", "Magic6 Pro 5G"), ("Phone", "HONOR", "Magic V3"),
            ("Phone", "HONOR", "400 Pro 5G"), ("Phone", "HONOR", "400 5G"), ("Phone", "HONOR", "200 Pro 5G"), ("Phone", "HONOR", "200 5G"),
            ("Phone", "HONOR", "X9c"), ("Phone", "HONOR", "X9b"), ("Phone", "HONOR", "X8a"), ("Phone", "HONOR", "X8"), ("Phone", "HONOR", "X7b"), ("Phone", "HONOR", "X6b"),
            ("Phone", "HONOR", "Play 60"), ("Phone", "HONOR", "Play 9A"),

            ("Phone", "Huawei", "Mate 70 Pro"), ("Phone", "Huawei", "Mate 60 Pro"), ("Phone", "Huawei", "Pura 80 Ultra"), ("Phone", "Huawei", "Pura 70 Ultra"), ("Phone", "Huawei", "Pura 70 Pro"), ("Phone", "Huawei", "Pura 70"),
            ("Phone", "Huawei", "Nova 13"), ("Phone", "Huawei", "Nova 13i"), ("Phone", "Huawei", "Nova 12s"), ("Phone", "Huawei", "Nova 12i"), ("Phone", "Huawei", "Nova 11"),
            ("Phone", "Huawei", "Y9s"), ("Phone", "Huawei", "Y7a"), ("Phone", "Huawei", "Y6p"),

            ("Phone", "Infinix", "NOTE 50 Pro+ 5G"), ("Phone", "Infinix", "NOTE 50 Pro 5G"), ("Phone", "Infinix", "NOTE 50 5G"),
            ("Phone", "Infinix", "NOTE 40 Pro+ 5G"), ("Phone", "Infinix", "NOTE 40 Pro 5G"), ("Phone", "Infinix", "NOTE 40 5G"), ("Phone", "Infinix", "NOTE 40"), ("Phone", "Infinix", "NOTE 30 Pro"),
            ("Phone", "Infinix", "ZERO 40 5G"), ("Phone", "Infinix", "ZERO 40"), ("Phone", "Infinix", "ZERO 30 5G"),
            ("Phone", "Infinix", "HOT 60 Pro+ 5G"), ("Phone", "Infinix", "HOT 60 Pro 5G"), ("Phone", "Infinix", "HOT 50 Pro+"), ("Phone", "Infinix", "HOT 50"),
            ("Phone", "Infinix", "SMART 9"), ("Phone", "Infinix", "SMART 8"), ("Phone", "Infinix", "GT 20 Pro"),

            ("Phone", "TECNO", "PHANTOM V Fold2 5G"), ("Phone", "TECNO", "PHANTOM V Flip2 5G"), ("Phone", "TECNO", "PHANTOM X2 Pro 5G"),
            ("Phone", "TECNO", "CAMON 40 Pro 5G"), ("Phone", "TECNO", "CAMON 40 5G"), ("Phone", "TECNO", "CAMON 30 Pro 5G"), ("Phone", "TECNO", "CAMON 30S"), ("Phone", "TECNO", "CAMON 20 Pro 5G"),
            ("Phone", "TECNO", "POVA 7 Ultra 5G"), ("Phone", "TECNO", "POVA 6 Pro 5G"), ("Phone", "TECNO", "POVA 6 Neo"),
            ("Phone", "TECNO", "SPARK 30 Pro+"), ("Phone", "TECNO", "SPARK 30"), ("Phone", "TECNO", "SPARK GO 1"), ("Phone", "TECNO", "SPARK 20 Pro+"),

            ("Phone", "itel", "S25"), ("Phone", "itel", "S24"), ("Phone", "itel", "P65"), ("Phone", "itel", "P55"),
            ("Phone", "itel", "A80"), ("Phone", "itel", "A70"), ("Phone", "itel", "A60"), ("Phone", "itel", "A50"), ("Phone", "itel", "A23"), ("Phone", "itel", "A18"),

            ("Phone", "Nokia", "G42 5G"), ("Phone", "Nokia", "G21"), ("Phone", "Nokia", "G11"), ("Phone", "Nokia", "C32"), ("Phone", "Nokia", "C31"), ("Phone", "Nokia", "105 Classic"),

            ("Phone", "Google", "Pixel 11 Pro XL"), ("Phone", "Google", "Pixel 11 Pro"), ("Phone", "Google", "Pixel 11"),
            ("Phone", "Google", "Pixel 10 Pro XL"), ("Phone", "Google", "Pixel 10 Pro"), ("Phone", "Google", "Pixel 10"), ("Phone", "Google", "Pixel 10a"),
            ("Phone", "Google", "Pixel 9 Pro XL"), ("Phone", "Google", "Pixel 9 Pro"), ("Phone", "Google", "Pixel 9"), ("Phone", "Google", "Pixel 9a"),
            ("Phone", "Google", "Pixel 8 Pro"), ("Phone", "Google", "Pixel 8"), ("Phone", "Google", "Pixel 8a"),
            ("Phone", "Google", "Pixel 7 Pro"), ("Phone", "Google", "Pixel 7"), ("Phone", "Google", "Pixel 7a"), ("Phone", "Google", "Pixel 6a"),

            ("Phone", "OnePlus", "13"), ("Phone", "OnePlus", "13R"), ("Phone", "OnePlus", "12"), ("Phone", "OnePlus", "12R"),
            ("Phone", "OnePlus", "Nord 5"), ("Phone", "OnePlus", "Nord CE 5"), ("Phone", "OnePlus", "Nord 4"), ("Phone", "OnePlus", "Nord 3"), ("Phone", "OnePlus", "Nord N30 SE"),

            ("Phone", "Nothing", "Phone (3a) Pro"), ("Phone", "Nothing", "Phone (3a)"), ("Phone", "Nothing", "Phone (4a) Pro"), ("Phone", "Nothing", "Phone (3)"),
            ("Phone", "Nothing", "Phone (2a) Plus"), ("Phone", "Nothing", "Phone (2a)"), ("Phone", "Nothing", "Phone (2)"), ("Phone", "Nothing", "CMF Phone 2 Pro"),

            ("Phone", "ASUS", "ROG Phone 9 Pro"), ("Phone", "ASUS", "ROG Phone 9"), ("Phone", "ASUS", "ROG Phone 8 Pro"),
            ("Phone", "ASUS", "Zenfone 12 Ultra"), ("Phone", "ASUS", "Zenfone 11 Ultra"), ("Phone", "ASUS", "Zenfone 10"),

            ("Phone", "Motorola", "Edge 60 Pro"), ("Phone", "Motorola", "Edge 60 Fusion"), ("Phone", "Motorola", "Edge 50 Ultra"), ("Phone", "Motorola", "Edge 50 Fusion"),
            ("Phone", "Motorola", "Razr 60 Ultra"), ("Phone", "Motorola", "Razr 50 Ultra"), ("Phone", "Motorola", "Moto G85 5G"), ("Phone", "Motorola", "Moto G54 5G"), ("Phone", "Motorola", "Moto G34 5G"),

            ("Phone", "ZTE", "nubia Z60 Ultra"), ("Phone", "ZTE", "nubia Neo 3 5G"), ("Phone", "ZTE", "Blade A75 5G"), ("Phone", "ZTE", "Blade V60 Design"),

            ("Phone", "Sony", "Xperia 1 VI"), ("Phone", "Sony", "Xperia 1 V"), ("Phone", "Sony", "Xperia 10 VI"), ("Phone", "Sony", "Xperia 5 V"),

            ("Phone", "Cherry Mobile", "Aqua S10 Pro"), ("Phone", "Cherry Mobile", "Aqua S9"), ("Phone", "Cherry Mobile", "Flare S10"), ("Phone", "Cherry Mobile", "Flare Y7"), ("Phone", "Cherry Mobile", "Flare X5"),

            ("Phone", "TCL", "50 Pro 5G"), ("Phone", "TCL", "50 5G"), ("Phone", "TCL", "40 SE"), ("Phone", "TCL", "505"),

            ("Computer", "Dell", "OptiPlex 7020"), ("Computer", "Dell", "OptiPlex 7410 All-in-One"), ("Computer", "Dell", "XPS Desktop 8960"),
            ("Computer", "Dell", "Alienware Aurora R16"), ("Computer", "Dell", "Precision 3680 Tower"),
            ("Computer", "HP", "OMEN 35L Desktop"), ("Computer", "HP", "Victus 15L Desktop"), ("Computer", "HP", "Pavilion Desktop TP01"),
            ("Computer", "HP", "EliteDesk 800 G9"), ("Computer", "HP", "Z2 Tower G9"),
            ("Computer", "Lenovo", "ThinkCentre M90t"), ("Computer", "Lenovo", "Legion Tower 7i"), ("Computer", "Lenovo", "IdeaCentre 5"),
            ("Computer", "Lenovo", "ThinkStation P3 Tower"),
            ("Computer", "Acer", "Aspire TC-1780"), ("Computer", "Acer", "Predator Orion 7000"), ("Computer", "Acer", "Veriton X4690G"),
            ("Computer", "ASUS", "ROG Strix G16CH"), ("Computer", "ASUS", "ProArt Station PD5"), ("Computer", "ASUS", "ExpertCenter D700ME"),
            ("Computer", "MSI", "MAG Infinite S3"), ("Computer", "MSI", "MPG Velox"),
            ("Computer", "Apple", "iMac 24\" (M4)"), ("Computer", "Apple", "Mac mini (M4)"), ("Computer", "Apple", "Mac Studio (M4 Max)"), ("Computer", "Apple", "Mac Pro (M4 Ultra)"),
            ("Computer", "Custom Build", "ATX Desktop PC"), ("Computer", "Custom Build", "Mini-ITX Desktop PC")
        };

        private static readonly (string Name, string Category, string Scope, string Description, decimal Price, string Turnaround, int Warranty)[] Services =
        {
            ("Samsung Galaxy Front Camera Module Replacement", "Phone", "Samsung", "OEM Samsung front camera module replacement with face-unlock and selfie verification.", 1500.00m, "1-2 hrs", 90),
            ("Samsung Galaxy Rear Camera Module Replacement", "Phone", "Samsung", "Multi-lens Samsung rear camera assembly replacement with OIS calibration.", 2400.00m, "2 hrs", 90),
            ("Samsung Galaxy Loudspeaker & Earpiece Replacement", "Phone", "Samsung", "Main loudspeaker and earpiece driver replacement with audio output testing.", 1400.00m, "1-2 hrs", 90),
            ("Samsung Galaxy Microphone & Flex Repair", "Phone", "Samsung", "Mic flex replacement and noise-cancelling mic calibration for calls and recording.", 1200.00m, "1-2 hrs", 90),
            ("Samsung Galaxy Power & Volume Button Flex Repair", "Phone", "Samsung", "Power and volume key flex replacement with click-response verification.", 1300.00m, "1-2 hrs", 90),
            ("Samsung Galaxy Vibration Motor Replacement", "Phone", "Samsung", "Haptic vibration motor replacement with strength calibration.", 1100.00m, "Under 1 hr", 90),
            ("Samsung Galaxy Screen Glass-Only Restoration", "Phone", "Samsung", "Front glass replacement using the original AMOLED panel with OCA lamination.", 3200.00m, "3-4 hrs", 60),
            ("Samsung Galaxy Frame & Housing Replacement", "Phone", "Samsung", "Bent or cracked mid-frame replacement with full chassis reseal.", 3800.00m, "1 business day", 90),
            ("Samsung Galaxy Fold Hinge & Inner Display Repair", "Phone", "Samsung", "Fold hinge alignment, flex-cable replacement, and inner foldable panel service.", 12500.00m, "2-3 business days", 60),
            ("Samsung Galaxy Motherboard & No-Power Board Repair", "Phone", "Samsung", "Board-level diagnostics, PMIC and charging IC micro-soldering for dead units.", 4800.00m, "2-3 business days", 60),
            ("Samsung Galaxy Software Flash, FRP & Firmware Reset", "Phone", "Samsung", "Odin firmware flash, FRP removal guidance, and post-repair software setup.", 900.00m, "1-2 hrs", 30),
            ("Samsung Galaxy Wireless Charging Coil Repair", "Phone", "Samsung", "Wireless charging coil and NFC antenna assembly replacement.", 1300.00m, "1-2 hrs", 90),
            ("Samsung Galaxy SIM Tray & Reader Repair", "Phone", "Samsung", "SIM tray, reader, and signal antenna flex repair with network testing.", 1200.00m, "1-2 hrs", 90),

            ("iPhone Rear Camera Module Replacement", "Phone", "Apple", "OEM-spec iPhone rear camera replacement with focus, OIS, and flash testing.", 3200.00m, "2 hrs", 90),
            ("iPhone Front Camera & Face ID Repair", "Phone", "Apple", "TrueDepth front camera repair with Face ID pairing and alignment.", 3900.00m, "2-3 hrs", 60),
            ("iPhone Earpiece & Loudspeaker Replacement", "Phone", "Apple", "Top earpiece and bottom loudspeaker replacement with stereo output test.", 1800.00m, "1-2 hrs", 90),
            ("iPhone Microphone Flex Repair", "Phone", "Apple", "Charging flex microphone and noise-cancelling mic replacement.", 1500.00m, "1-2 hrs", 90),
            ("iPhone Power & Volume Flex / Silent Switch Repair", "Phone", "Apple", "Power button, volume keys, and mute switch flex replacement.", 1700.00m, "1-2 hrs", 90),
            ("iPhone Taptic Engine (Haptic) Replacement", "Phone", "Apple", "Taptic Engine replacement with haptic feedback calibration.", 1900.00m, "1-2 hrs", 90),
            ("iPhone Screen Glass-Only Refurbishment", "Phone", "Apple", "Front glass replacement on the original OLED with OCA lamination and TrueTone transfer.", 3800.00m, "3-4 hrs", 60),
            ("iPhone Housing & Frame Replacement", "Phone", "Apple", "Rear housing, frame, and side-button assembly replacement with reseal.", 4600.00m, "1 business day", 90),
            ("iPhone Face ID / TrueDepth Array Repair", "Phone", "Apple", "Dot projector and infrared camera repair with Face ID re-pairing.", 4800.00m, "1 business day", 60),
            ("iPhone Logic Board No-Power Micro-Soldering", "Phone", "Apple", "Board-level fault finding, PMIC/tristar replacement, and data-preserving rescue.", 5500.00m, "2-3 business days", 60),
            ("iPhone iOS Restore, iCloud & Activation Support", "Phone", "Apple", "DFU restore, iOS reinstall, and activation-lock recovery guidance.", 1000.00m, "1-2 hrs", 30),
            ("iPhone Wireless Charging Coil Repair", "Phone", "Apple", "MagSafe wireless charging coil and magnet ring replacement.", 1600.00m, "1-2 hrs", 90),
            ("iPhone SIM Reader & Tray Repair", "Phone", "Apple", "SIM reader flex replacement with carrier signal verification.", 1400.00m, "1-2 hrs", 90),

            ("Android Rear Camera Module Replacement", "Phone", "Android", "OEM-grade rear camera assembly replacement with focus and flash testing.", 1900.00m, "2 hrs", 90),
            ("Android Front Camera Module Replacement", "Phone", "Android", "Front camera replacement with face-unlock and video call testing.", 1300.00m, "1-2 hrs", 90),
            ("Android Loudspeaker & Earpiece Replacement", "Phone", "Android", "Loudspeaker and earpiece driver replacement with audio diagnostics.", 1200.00m, "1-2 hrs", 90),
            ("Android Microphone & Flex Repair", "Phone", "Android", "Main and secondary microphone flex repair with call-quality testing.", 1000.00m, "1-2 hrs", 90),
            ("Android Power & Volume Button Flex Repair", "Phone", "Android", "Power and volume key flex replacement with tactile response check.", 1100.00m, "1-2 hrs", 90),
            ("Android Vibration Motor Replacement", "Phone", "Android", "Vibration motor replacement with haptic strength calibration.", 900.00m, "Under 1 hr", 90),
            ("Android Screen Glass-Only Restoration", "Phone", "Android", "Front glass replacement on the original display using OCA lamination.", 2600.00m, "3-4 hrs", 60),
            ("Android Frame & Housing Replacement", "Phone", "Android", "Bent frame or cracked housing replacement with chassis reseal.", 2900.00m, "1 business day", 90),
            ("Android Motherboard & No-Power Board Repair", "Phone", "Android", "Charging IC, power rail, and CPU fault board-level repair for dead units.", 4200.00m, "2-3 business days", 60),
            ("Android Software Flash, FRP & Firmware Reset", "Phone", "Android", "Stock firmware flash, FRP reset guidance, and post-repair software setup.", 800.00m, "1-2 hrs", 30),
            ("Android Wireless Charging Coil Repair", "Phone", "Android", "Wireless charging coil and NFC antenna module replacement.", 1100.00m, "1-2 hrs", 90),
            ("Android SIM Tray & Reader Repair", "Phone", "Android", "SIM tray, card reader, and antenna flex repair with network testing.", 1000.00m, "1-2 hrs", 90),

            ("Laptop Cooling Fan Cleaning & Overhaul", "Laptop", "All", "Deep fan, heatsink, and vent cleaning with fan bearing lubrication.", 1200.00m, "Same-day (3 hrs)", 90),
            ("Laptop USB / HDMI / Audio Jack Port Repair", "Laptop", "All", "Port replacement or re-soldering for USB, HDMI, and 3.5mm audio jacks.", 2600.00m, "1 business day", 90),
            ("Laptop Speaker Replacement", "Laptop", "All", "Left/right laptop speaker module replacement with audio balance testing.", 1800.00m, "1 business day", 90),
            ("Laptop Webcam & Microphone Repair", "Laptop", "All", "Integrated webcam, microphone array, and camera flex repair.", 2200.00m, "1 business day", 90),
            ("Laptop Trackpad Module Replacement", "Laptop", "All", "Precision trackpad module and click mechanism replacement.", 2500.00m, "1 business day", 90),
            ("Laptop Hinge Replacement & Chassis Reinforcement", "Laptop", "All", "Broken hinge replacement with chassis mounting-point reinforcement.", 2800.00m, "1-2 business days", 90),
            ("Laptop Liquid Damage Board Recovery", "Laptop", "All", "Ultrasonic motherboard cleaning and corrosion-damaged component replacement.", 4500.00m, "2-3 business days", 60),
            ("Laptop OS Reinstall & Driver Setup", "Laptop", "All", "Clean Windows/macOS install with drivers, updates, and essential apps.", 1500.00m, "2-3 hrs", 30),
            ("Laptop CMOS Battery & RTC Repair", "Laptop", "All", "CMOS battery replacement and real-time clock circuit repair.", 900.00m, "Same-day (2 hrs)", 180),
            ("Laptop Screen Cable & Backlight Repair", "Laptop", "All", "LVDS/eDP cable replacement and backlight fuse/inverter repair.", 3400.00m, "1-2 business days", 90),

            ("Desktop Motherboard Diagnostic & Repair", "Computer", "All", "Board-level diagnostics, capacitor and VRM repair, and POST verification for desktop PCs.", 3500.00m, "2-3 business days", 60),
            ("CPU / Processor Replacement & Socket Repair", "Computer", "All", "Processor replacement, bent-pin socket repair, and thermal paste renewal with burn-in testing.", 2800.00m, "1 business day", 90),
            ("RAM / Memory Module Upgrade & Replacement", "Computer", "All", "Memory module replacement or capacity upgrade with full stability and speed testing.", 1200.00m, "1-2 hrs", 180),
            ("Graphics Card (GPU) Replacement & Repair", "Computer", "All", "GPU replacement, fan and thermal pad service, and driver validation with stress testing.", 4500.00m, "1 business day", 90),
            ("Power Supply Unit (PSU) Replacement", "Computer", "All", "Certified PSU replacement with voltage, load, and protection-circuit testing.", 2200.00m, "Same-day (2 hrs)", 180),
            ("SSD / HDD Installation & Data Transfer", "Computer", "All", "Drive installation or upgrade with bit-for-bit data cloning and health check.", 1800.00m, "2-3 hrs", 180),
            ("Desktop Cooling & Fan Cleaning Service", "Computer", "All", "Full dust cleanup, fan lubrication, heatsink cleaning, and temperature benchmarking.", 1000.00m, "Same-day (2 hrs)", 90),
            ("CMOS Battery & BIOS Reset / Configuration", "Computer", "All", "CMOS battery replacement, BIOS reset, boot order setup, and clock verification.", 900.00m, "1-2 hrs", 180),
            ("Case Ports & Front Panel Cable Repair", "Computer", "All", "USB, audio, and power-button front panel cable repair or replacement.", 1600.00m, "1 business day", 90),
            ("Operating System Installation (Windows / macOS)", "Computer", "All", "Clean Windows 11 or macOS install with activation check, updates, and essential apps.", 1200.00m, "2-3 hrs", 30),
            ("Driver Installation & System Updates", "Computer", "All", "Chipset, GPU, audio, and network driver updates plus full Windows update pass.", 800.00m, "1-2 hrs", 30),
            ("Virus & Malware Removal / System Cleanup", "Computer", "All", "Full malware scan and removal, junk cleanup, and startup optimization.", 1000.00m, "2-3 hrs", 30),
            ("Data Backup & Recovery Service", "Computer", "All", "Full drive backup or file recovery from failing storage with verified copies.", 2000.00m, "1-2 business days", 30),
            ("Wi-Fi / Network Card Repair & Setup", "Computer", "All", "Wi-Fi adapter or LAN port repair with driver setup and connection testing.", 1300.00m, "1-2 hrs", 90)
        };

        public static string BuildSeedSql()
        {
            StringBuilder sb = new();

            sb.Append("INSERT INTO DeviceCatalog (DeviceType, Brand, ModelName) SELECT v.DeviceType, v.Brand, v.ModelName FROM (VALUES ");
            for (int i = 0; i < Devices.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append($"({Q(Devices[i].Type)}, {Q(Devices[i].Brand)}, {Q(Devices[i].Model)})");
            }
            sb.Append(") v(DeviceType, Brand, ModelName) WHERE NOT EXISTS (SELECT 1 FROM DeviceCatalog d ");
            sb.Append("WHERE d.DeviceType = v.DeviceType AND d.Brand = v.Brand AND d.ModelName = v.ModelName);");

            sb.Append("INSERT INTO RepairServices (ServiceName, DeviceCategory, BrandScope, Description, BasePrice, TurnaroundEstimate, WarrantyDays, IsActive) ");
            sb.Append("SELECT v.ServiceName, v.DeviceCategory, v.BrandScope, v.Description, v.BasePrice, v.TurnaroundEstimate, v.WarrantyDays, TRUE FROM (VALUES ");
            for (int i = 0; i < Services.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                var s = Services[i];
                sb.Append($"({Q(s.Name)}, {Q(s.Category)}, {Q(s.Scope)}, {Q(s.Description)}, {s.Price.ToString(System.Globalization.CultureInfo.InvariantCulture)}, {Q(s.Turnaround)}, {s.Warranty})");
            }
            sb.Append(") v(ServiceName, DeviceCategory, BrandScope, Description, BasePrice, TurnaroundEstimate, WarrantyDays) WHERE NOT EXISTS (SELECT 1 FROM RepairServices r ");
            sb.Append("WHERE r.ServiceName = v.ServiceName AND r.BrandScope = v.BrandScope);");

            return sb.ToString();
        }

        private static string Q(string value) => "'" + value.Replace("'", "''") + "'";
    }
}
