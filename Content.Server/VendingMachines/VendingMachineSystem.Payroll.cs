// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.Payroll;
using Content.Server.Cargo.Components;
using Content.Server.Spawners.Components;
using Content.Shared._Mini.Typan;
using Content.Shared.Clothing.Components;
using Content.Shared.Interaction;
using Content.Shared.Prototypes;
using Content.Shared.Station;
using Content.Shared.VendingMachines;

namespace Content.Server.VendingMachines;

public sealed partial class VendingMachineSystem
{
    [Dependency] private readonly PayrollSystem _payroll = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedStationSystem _station = default!;
    [Dependency] private readonly IComponentFactory _componentFactory = default!;

    public const int DefaultVendPrice = 100;

    private const int ClothingFallbackPrice = 80;
    private const int ConsumableFallbackPrice = 50;

    // Per-item prices. Weapons, ammunition, tools and other goods whose value differs from the
    // rest of the pack are listed explicitly so one machine can have a range of prices.
    // Weapons stay tiered by lethality: pistols and less-lethal gear are affordable, long guns cost
    // several shifts' pay.
    private static readonly Dictionary<string, int> ItemPrices = new()
    {
        // Lethal firearms
        ["WeaponPistolMk58"] = 5000,
        ["WeaponPistolViper"] = 7000,
        ["WeaponPistolCobra"] = 9500,
        ["WeaponRevolverDeckard"] = 8000,
        ["WeaponRevolverInspector"] = 10000,
        ["WeaponLaserGun"] = 18000,
        ["WeaponLaserCarbine"] = 26000,
        ["WeaponShotgunDoubleBarreled"] = 12500,
        ["WeaponShotgunKammerer"] = 20000,
        ["WeaponShotgunEnforcer"] = 28000,
        ["WeaponRifleLecter"] = 24000,
        ["WeaponRifleEstoc"] = 32000,
        ["WeaponRifleDragunov"] = 40000,

        // Lethal ammunition and magazines
        ["MagazineBoxPistol"] = 1400,
        ["MagazineBoxRifle"] = 2000,
        ["MagazineBoxMagnum"] = 1300,
        ["MagazineBoxCaselessRifle"] = 1800,
        ["MagazineBoxLightRifleBig"] = 1800,
        ["BoxLethalshot"] = 1600,
        ["MagazinePistol"] = 450,
        ["MagazinePistolEmpty"] = 120,
        ["MagazineRifle"] = 800,
        ["MagazineRifleEmpty"] = 200,
        ["MagazineShotgun"] = 750,
        ["MagazineShotgunBeanbag"] = 500,
        ["SpeedLoaderPistol"] = 300,
        ["SpeedLoaderMagnum"] = 400,

        // Ship turret ammunition
        ["MiniShuttleMachineGunAmmo"] = 1200,
        ["MiniShuttleLaserAmmo"] = 1500,
        ["MiniShuttleIonAmmo"] = 2000,
        ["MiniShuttleGrenadeAmmo"] = 2500,
        ["MiniShuttleAutocannonAmmo"] = 2000,
        ["MiniShuttleRailgunAmmo"] = 5000,
        ["MiniShuttleRocketAmmo"] = 3000,

        // Practice and less-lethal ammunition
        ["MagazineBoxPistolPractice"] = 250,
        ["MagazineBoxRiflePractice"] = 300,
        ["MagazineBoxMagnumPractice"] = 200,
        ["MagazineBoxCaselessRiflePractice"] = 250,
        ["MagazineBoxLightRiflePractice"] = 300,
        ["BoxShotgunPractice"] = 300,
        ["MagazinePistolPractice"] = 160,
        ["MagazineRiflePractice"] = 240,
        ["SpeedLoaderPistolPractice"] = 60,
        ["SpeedLoaderMagnumPractice"] = 80,
        ["SpeedLoaderPistolRubber"] = 200,
        ["SpeedLoaderMagnumRubber"] = 250,
        ["BoxCartridgeCap"] = 40,
        ["BoxDarts"] = 60,
        ["BoxDonkSoftBox"] = 60,
        ["TargetDarts"] = 40,

        // Less-lethal weapons, security tools and bounty hunter gear
        ["Flash"] = 350,
        ["FlashlightSeclite"] = 300,
        ["Stunbaton"] = 1100,
        ["WeaponDisabler"] = 1800,
        ["WeaponDisablerSEC"] = 2250,
        ["WeaponDisablerPractice"] = 300,
        ["WeaponDisablerSMG"] = 3400,
        ["WeaponRifleFoam"] = 600,
        ["WeaponLaserCarbinePractice"] = 450,
        ["WeaponShotgunDoubleBarreledRubber"] = 3000,
        ["FoamCrossbow"] = 450,
        ["RevolverCapGun"] = 220,
        ["RiotShield"] = 900,
        ["RiotBulletShield"] = 1100,
        ["RiotLaserShield"] = 1350,
        ["ThrowingKnife"] = 650,
        ["CombatKnife"] = 750,
        ["PolymerBaton"] = 900,
        ["SpearTelescopic"] = 1100,
        ["BolaEnergy"] = 600,
        ["PepperSpray"] = 380,
        ["SurvivalKnife"] = 500,
        ["ClothingHandsKnuckleDusters"] = 600,
        ["SecurityWhistle"] = 150,
        ["Handcuffs"] = 300,
        ["Zipties"] = 150,
        ["PanicButton"] = 380,
        ["SecHypo"] = 1100,
        ["RadioHandheldSecurity"] = 380,
        ["GrenadeFlashBang"] = 380,
        ["TearGasGrenade"] = 450,
        ["ClusterBangFull"] = 600,
        ["GrenadeStinger"] = 450,
        ["WeaponMeleeNeedle"] = 380,
        ["WeaponFlareGunSecurity"] = 600,
        ["SarinGasGrenade"] = 750,
        ["CartridgeEpinephrine"] = 300,
        ["CartridgeSaline"] = 220,
        ["CartridgeBicaridine"] = 300,
        ["CartridgeDermaline"] = 300,
        ["BoxFolderClipboard"] = 110,
        ["BoxForensicPad"] = 220,
        ["ClothingBeltMilitaryWebbing"] = 650,
        ["ClothingEyesGlassesMercenary"] = 380,
        ["ClothingEyesGlassesNoir"] = 300,
        ["ClothingEyesGlassesSunglasses"] = 220,
        ["ClothingHeadHatDetGadget"] = 600,
        ["ClothingShoesBootsCombat"] = 300,
        ["ClothingShoesBootsJack"] = 260,
        ["ClothingUniformJumpsuitMercenary"] = 220,
        ["ForensicScanner"] = 1100,
        ["LogProbeCartridge"] = 900,
        ["PinpointerUniversal"] = 1100,

        ["ClothingOuterArmorBasicSlim"] = 1200,
        ["ClothingOuterArmorCaptainCarapace"] = 3500,
        ["ClothingOuterArmoredJacketCentralCommand"] = 3000,
        ["ClothingHeadHelmetBasic"] = 600,
        ["ClothingHeadHelmetBasicAlt"] = 600,
        ["ClothingHeadHelmetFire"] = 350,
        ["ClothingOuterSuitFire"] = 750,
        ["ClothingHeadHelmetAtmosFire"] = 500,
        ["ClothingOuterSuitAtmosFire"] = 1100,
        ["WeaponWaterBlaster"] = 180,
        ["WeaponWaterPistol"] = 140,

        // EVA, salvage and exploration equipment
        ["ClothingHeadHelmetEVA"] = 450,
        ["ClothingMaskGas"] = 180,
        ["ClothingOuterCoatBomber"] = 500,
        ["ClothingOuterHardsuitSpatio"] = 3500,
        ["ClothingShoesBootsMag"] = 1750,
        ["EncryptionKeyCargo"] = 550,
        ["EncryptionKeyCommon"] = 550,
        ["EncryptionKeyEngineering"] = 550,
        ["EncryptionKeyMedical"] = 550,
        ["EncryptionKeyScience"] = 550,
        ["HandHeldMassScanner"] = 700,
        ["JetpackMiniFilled"] = 2450,
        ["RadioHandheld"] = 280,
        ["Crowbar"] = 120,
        ["Pickaxe"] = 400,
        ["OreBag"] = 150,
        ["Flare"] = 55,
        ["FlashlightLantern"] = 210,
        ["HandheldGPSBasic"] = 350,
        ["WeaponGrapplingGun"] = 1400,
        ["WeaponProtoKineticAccelerator"] = 2800,
        ["SeismicCharge"] = 400,
        ["FultonBeacon"] = 280,
        ["Fulton"] = 105,
        ["PlushieCarp"] = 210,

        // Fuel and life support
        ["AmeJar"] = 1400,
        ["JugWeldingFuel"] = 450,
        ["WeldingFuelTankFull"] = 1100,
        ["DoubleEmergencyNitrogenTankFilled"] = 850,
        ["DoubleEmergencyOxygenTankFilled"] = 850,
        ["NitrogenTankFilled"] = 550,
        ["OxygenTankFilled"] = 550,

        // Medical supplies
        ["Bloodpack"] = 240,
        ["BodyBagFolded"] = 120,
        ["BoxFolderWhite"] = 60,
        ["Brutepack"] = 90,
        ["ClothingEyesEyepatchHudMedical"] = 700,
        ["ClothingEyesHudMedical"] = 550,
        ["EmergencyMedipen"] = 180,
        ["Gauze"] = 60,
        ["HandheldHealthAnalyzer"] = 500,
        ["Ointment"] = 60,
        ["WehMedipen"] = 300,
        ["BikeHornImplanter"] = 700,
        ["LightImplanter"] = 600,
        ["SadTromboneImplanter"] = 700,
        ["TrackingImplanter"] = 1800,
        ["MedTekCartridge"] = 1500,

        // Flatpack machines
        ["AmePartFlatpack"] = 4800,
        ["CrewMonitoringComputerFlatpack"] = 2000,
        ["CrewMonitoringServerFlatpack"] = 3200,
        ["FaxMachineFlatpack"] = 1200,
        ["GyroscopeFlatpack"] = 4000,
        ["HydroponicsTrayFlatpack"] = 2000,
        ["MaterialSiloFlatpack"] = 4800,
        ["MedicalBiofabricatorFlatpack"] = 6400,
        ["MedicalScannerFlatpack"] = 5600,
        ["NFHolopadShipFlatpack"] = 4800,
        ["PrinterDocFlatpack"] = 1200,
        ["ResearchComputerFlatpack"] = 2400,
        ["ShredderFlatpack"] = 1200,
        ["SlotMachineFlatpack"] = 2400,
        ["SolarAssemblyFlatpack"] = 2000,
        ["SpaceHeaterFlatpack"] = 950,
        ["StationBeaconPart"] = 400,
        ["TeslaCoilFlatpack"] = 3200,
        ["TeslaGroundingRodFlatpack"] = 1600,
        ["ThrusterFlatpack"] = 4800,
        ["HoverbikeFlatpack"] = 15000,
        ["MiniShuttleMachineGunFlatpack"] = 10000,
        ["MiniShuttleLaserFlatpack"] = 12000,
        ["ThrusterTier2Flatpack"] = 20000,
        ["ThrusterTier3Flatpack"] = 45000,

        // Engineering, tools and electronics
        ["ClothingEyesGlassesMeson"] = 800,
        ["ClothingEyesGlassesThermal"] = 1950,
        ["ClothingHandsGlovesColorYellow"] = 260,
        ["ClothingHeadHatCone"] = 65,
        ["ClothingHeadHatWelding"] = 200,
        ["ConstructionBag"] = 500,
        ["CrowbarYellow"] = 320,
        ["DoorElectronics"] = 320,
        ["DrinkBeerCan"] = 40,
        ["GeigerCounter"] = 500,
        ["InflatableDoorStack"] = 200,
        ["InflatableWallStack"] = 130,
        ["Multitool"] = 260,
        ["PowerCellMedium"] = 500,
        ["CowToolboxFilled"] = 1300,
        ["Beaker"] = 130,
        ["CableApcStack"] = 130,
        ["CableHVStack"] = 160,
        ["CableMVStack"] = 140,
        ["CapacitorStockPart"] = 65,
        ["Igniter"] = 65,
        ["MatterBinStockPart"] = 65,
        ["MicroManipulatorStockPart"] = 65,
        ["PowerCellSmallPrinted"] = 130,
        ["RemoteSignaller"] = 100,
        ["Screwdriver"] = 100,
        ["Wirecutter"] = 100,
        ["LeftArmBorg"] = 650,
        ["ProximitySensor"] = 100,
        ["AppraisalTool"] = 320,
        ["ClothingBeltUtility"] = 400,
        ["GasAnalyzer"] = 400,
        ["NetworkConfigurator"] = 450,
        ["SprayPainter"] = 260,
        ["SprayPainterAmmo"] = 65,
        ["trayScanner"] = 100,
        ["Welder"] = 320,
        ["Wrench"] = 130,

        // Stationery and office supplies
        ["BoxPaper"] = 75,
        ["Envelope"] = 30,
        ["BoxEnvelope"] = 30,
        ["LuxuryPen"] = 250,
        ["Paper"] = 15,
        ["PaperCaptainsThoughts"] = 250,
        ["PaperOffice"] = 30,
        ["ParcelWrap"] = 40,
        ["Pen"] = 25,
        ["AccessConfigurator"] = 750,
        ["BoxFolderBlue"] = 50,
        ["BoxFolderGreen"] = 50,
        ["BoxFolderRed"] = 50,
        ["BoxFolderYellow"] = 50,
        ["BrbSign"] = 75,
        ["ClothingHeadsetGrey"] = 150,
        ["DeskBell"] = 75,
        ["EncryptionKeyCommand"] = 500,
        ["EncryptionKeySecurity"] = 400,
        ["EncryptionKeyService"] = 250,
        ["HandLabeler"] = 200,
        ["PilotPDA"] = 300,
        ["DetectivePDA"] = 300,
        ["PrisonerIDCard"] = 100,
        ["RubberStampApproved"] = 100,
        ["RubberStampCaptain"] = 100,
        ["RubberStampDenied"] = 100,
        ["BalloonNT"] = 50,

        // NFSD outpost clothing and equipment (NfsdDrobe, NfsdTech)
        ["ClothingOuterHardsuitSecurity"] = 10500,
        ["ClothingHeadHelmetHardsuitSecurity"] = 1600,
        ["ClothingOuterArmorBasic"] = 1200,
        ["ClothingOuterArmorBulletproof"] = 2400,
        ["ClothingOuterArmorReflective"] = 2600,
        ["ClothingOuterArmorRiot"] = 2200,
        ["ClothingOuterArmorVeteranSecurity"] = 3000,
        ["ClothingOuterVestArmorSec"] = 900,
        ["ClothingBackpackDuffelSecurity"] = 300,
        ["ClothingBackpackMessengerSecurity"] = 300,
        ["ClothingBackpackSatchelSecurity"] = 300,
        ["ClothingBackpackSecurity"] = 300,
        ["ClothingBeltSecurity"] = 300,
        ["ClothingBeltSecurityWebbing"] = 380,
        ["ClothingEyesBlindfold"] = 75,
        ["ClothingEyesGlassesSecurity"] = 450,
        ["ClothingEyesHudSecurity"] = 600,
        ["ClothingEyesEyepatchHudSecurity"] = 750,
        ["ClothingHandsGlovesCombat"] = 300,
        ["ClothingHeadHatBeretHoS"] = 300,
        ["ClothingHeadHatBeretSecurity"] = 260,
        ["ClothingHeadHatBeretWarden"] = 300,
        ["ClothingHeadHatSecurityTrooper"] = 300,
        ["ClothingHeadsetSecurity"] = 300,
        ["ClothingMaskGasSecurity"] = 150,
        ["ClothingUniformJumpskirtSec"] = 220,
        ["ClothingUniformJumpskirtSecGrey"] = 220,
        ["ClothingUniformJumpsuitSec"] = 220,
        ["ClothingUniformJumpsuitSecBlue"] = 220,
        ["ClothingUniformJumpsuitSecGrey"] = 220,
        ["ClothingUniformJumpskirtOfLife"] = 750,
        ["CrowbarRed"] = 380,
        ["Tourniquet"] = 110,

        // Booze-O-Mat drinks and bar tools
        ["DrinkVacuumFlask"] = 200,
        ["DrinkFlaskBar"] = 200,
        ["DrinkShaker"] = 160,
        ["DrinkJigger"] = 100,
        ["DrinkIceBucket"] = 130,
        ["BarSpoon"] = 100,
        ["CustomDrinkJug"] = 200,
        ["DrinkBeerBottleFull"] = 100,
        ["DrinkAleBottleFull"] = 100,
        ["DrinkWineCan"] = 50,
        ["DrinkEnergyDrinkCan"] = 50,
        ["DrinkSodaWaterCan"] = 40,
        ["DrinkSolDryCan"] = 40,
        ["DrinkTonicWaterCan"] = 40,
        ["DrinkColaBottleFull"] = 65,
        ["DrinkSpaceMountainWindBottleFull"] = 65,
        ["DrinkSpaceUpBottleFull"] = 65,
        ["DrinkCoconutWaterCarton"] = 65,
        ["DrinkMilkCarton"] = 65,
        ["DrinkCreamCarton"] = 65,
        ["DrinkJuiceLimeCarton"] = 65,
        ["DrinkJuiceLemonCarton"] = 65,
        ["DrinkJuicePineappleCarton"] = 65,
        ["DrinkJuiceAppleCarton"] = 65,
        ["DrinkJuiceOrangeCarton"] = 65,
        ["DrinkJuiceTomatoCarton"] = 65,
        ["DrinkCampariBottleFull"] = 230,
        ["DrinkAbsintheBottleFull"] = 320,
        ["DrinkBlueCuracaoBottleFull"] = 200,
        ["DrinkCognacBottleFull"] = 290,
        ["DrinkGinBottleFull"] = 230,
        ["DrinkGildlagerBottleFull"] = 320,
        ["DrinkGrenadineBottleFull"] = 130,
        ["DrinkCoffeeLiqueurBottleFull"] = 200,
        ["DrinkMelonLiquorBottleFull"] = 200,
        ["DrinkPatronBottleFull"] = 320,
        ["DrinkRumBottleFull"] = 230,
        ["DrinkTequilaBottleFull"] = 230,
        ["DrinkVermouthBottleFull"] = 200,
        ["DrinkVodkaBottleFull"] = 230,
        ["DrinkWhiskeyBottleFull"] = 260,
        ["DrinkWineBottleFull"] = 200,
        ["DrinkChampagneBottleFull"] = 400,
        ["DrinkSakeBottleFull"] = 200,
        ["ChemistryBottleEthanol"] = 260,
        ["DrinkBottleOfNothingFull"] = 320,
        ["DrinkPoisonWinebottleFull"] = 320,

        // ChemVend extras
        ["DrinkLithiumFlask"] = 300,
        ["StrangePill"] = 180,
        ["ChemistryBottleToxin"] = 300,
        ["ChemistryBottleLead"] = 300,
        ["VestineChemistryVial"] = 600,
    };

    // LessLethalVend is the civilian less-lethal vending machine. Its weapons and protective gear
    // cost half the standard ItemPrices because they are not duty security equipment.
    private const float LessLethalVendDiscount = 0.5f;
    private static readonly HashSet<string> LessLethalVendDiscountedItems = new()
    {
        "Flash",
        "Stunbaton",
        "WeaponDisabler",
        "WeaponDisablerPractice",
        "WeaponDisablerSMG",
        "WeaponRifleFoam",
        "WeaponShotgunDoubleBarreledRubber",
        "RiotShield",
        "RiotBulletShield",
        "RiotLaserShield",
    };

    // Base shelf price per item for ordinary goods and packs whose items share one price tier.
    // Explicit ItemPrices entries take priority over this table.
    private static readonly Dictionary<string, int> PackPrices = new()
    {
        // Clothing, costumes and decoration
        ["ClothesMateInventory"] = 85,
        ["WinterDrobeInventory"] = 105,
        ["PrideDrobeInventory"] = 140,
        ["AutoDrobeInventory"] = 180,
        ["MagiVendInventory"] = 280,
        ["CuddlyCritterVendInventory"] = 105,
        ["PottedPlantVendInventory"] = 280,
        ["AutoTuneVendInventory"] = 500,

        // Drinks
        ["RobustSoftdrinksInventory"] = 25,
        ["BodaInventory"] = 25,
        ["PwrGameInventory"] = 25,
        ["ShamblersJuiceInventory"] = 25,
        ["StarkistInventory"] = 25,
        ["SpaceUpInventory"] = 25,
        ["SodaInventory"] = 25,
        ["DrGibbInventory"] = 25,
        ["SmiteInventory"] = 25,
        ["HotDrinksMachineInventory"] = 90,
        ["BoozeOMatInventory"] = 70,

        // Food, snacks and sweets
        ["CondimentInventory"] = 15,
        ["SweetToofInventory"] = 50,
        ["ChangInventory"] = 60,
        ["DiscountDansInventory"] = 60,
        ["SolsnackInventory"] = 60,
        ["GetmoreChocolateCorpInventory"] = 75,
        ["SustenanceInventory"] = 75,
        ["WeebVendInventory"] = 75,
        ["FitnessVendInventory"] = 90,
        ["DonutInventory"] = 100,
        ["HotfoodInventory"] = 120,

        // Tobacco, entertainment and miscellaneous
        ["GoodCleanFunInventory"] = 75,
        ["CigaretteMachineInventory"] = 90,
        ["CigaretteMachineInventoryDeluxe"] = 110,
        ["VendomatInventory"] = 150,
        ["VendomatPOIInventory"] = 150,

        // Trade post machines and their packs
        ["FlatpackVendInventory"] = 2250,
        ["ExpeditionaryFlatpackVendInventory"] = 2250,
        ["EngiVendPOIInventory"] = 300,
        ["YouToolPOIInventory"] = 220,
        ["TankDispenserEVAPOIInventory"] = 900,
        ["CiviMedVendInventory"] = 220,
        ["MailVendInventory"] = 60,
        ["VendingMachineFuelVendInventory"] = 750,
        ["NfsdDrobeInventory"] = 220,
        ["NfsdTechInventory"] = 380,
        ["NFPTechNfsdInventory"] = 150,
        ["NFPTechInventory"] = 150,
        ["AstroVendPOIInventory"] = 600,
        ["AstroVendInventory"] = 600,
        ["BountyVendPOIInventory"] = 220,
        ["BountyVendInventory"] = 220,
        ["LessLethalVendPOIInventory"] = 380,
        ["LessLethalVendInventory"] = 380,
        ["NonLethalVendInventory"] = 220,
        ["PickNPackPOIInventory"] = 1500,
        ["PickNPackInventory"] = 1500,
        ["WeaponryWorksVendPOIInventory"] = 1500,
        ["WeaponryWorksVendInventory"] = 1500,
        ["SalvageEquipmentInventory"] = 380,

        // Exempt department packs that can still be bought on trade posts
        ["CargoDrobeInventory"] = 85,
        ["JaniDrobeInventory"] = 85,
        ["DinnerwareInventory"] = 70,
        ["RoboticsInventory"] = 180,
        ["SecTechInventory"] = 210,
        ["ChemVendInventory"] = 210,
        ["DetDrobeInventory"] = 105,
        ["LawDrobeInventory"] = 105,
    };

    // Department gear, work supplies and service equipment stay free for anyone who can use the machine.
    // Ordinary consumer goods are priced in PackPrices above. Trade post machines charge for everything.
    private static readonly HashSet<string> ExemptVendingPacks = new()
    {
        // Department clothing
        "AtmosDrobeInventory",
        "BarDrobeInventory",
        "CargoDrobeInventory",
        "ChefDrobeInventory",
        "ChemDrobeInventory",
        "CuraDrobeInventory",
        "DetDrobeInventory",
        "EngiDrobeInventory",
        "GeneDrobeInventory",
        "HyDrobeInventory",
        "JaniDrobeInventory",
        "LawDrobeInventory",
        "MediDrobeInventory",
        "MiningDrobeInventory",
        "RoboDrobeInventory",
        "SciDrobeInventory",
        "SecDrobeInventory",
        "SyndieDrobeInventory",
        "ViroDrobeInventory",

        // Command and corporate roles
        "CaptainDrobeInventory",
        "CentDrobeInventory",
        "PTechInventory",
        "PTechTypanInventory",

        // Typan department clothing
        "AtmosDrobeTypanInventory",
        "CargoDrobeTypanInventory",
        "ChefDrobeTypanInventory",
        "ClothesMateTypanInventory",
        "EngiDrobeTypanInventory",
        "HyDrobeTypanInventory",
        "MediDrobeTypanInventory",
        "SciDrobeTypanInventory",
        "SecDrobeTypanInventory",
        "SyndieDrobeTypanInventory",

        // Security and special-role gear
        "AmmoVendInventory",
        "SecTechInventory",
        "CigaretteMachineInventoryDeluxe", // NTR and Blueshield corporate store

        // Chemistry, medical and hydroponics supplies
        "ChemVendInventory",
        "ChemVendInventorySyndicate",
        "NanoMedInventory",
        "NanoMedPlusInventory",
        "NanoMedCivilianInventory",
        "NanoMedCivilianWallInventory",
        "MegaSeedServitorInventory",
        "NutriMaxInventory",

        // Tools, engineering, science and salvage
        "EngiVendInventory",
        "YouToolInventory",
        "TankDispenserEVAInventory",
        "TankDispenserEngineeringInventory",
        "RoboticsInventory",
        "SalvageVendorInventory", // Delta-V salvage shop
        "SalvageEquipmentInventory", // VendingMachineSalvagePOI is free on stations, paid on trade posts

        // Service equipment
        "PietyVendInventory",
        "DinnerwareInventory",
        "ChefvendInventory",
        "BoozeOMatInventory",
        "HappyHonkDispenserInventory",
    };

    public override int GetVendPrice(string packId, string itemId, EntityUid? machine = null)
    {
        var tradePost = machine != null && IsTradePostMachine(machine.Value);

        if (!tradePost && machine != null && IsTypanMachine(machine.Value))
            return 0;

        if (!tradePost && ExemptVendingPacks.Contains(packId))
            return 0;

        if (packId is "LessLethalVendPOIInventory" or "LessLethalVendInventory" &&
            LessLethalVendDiscountedItems.Contains(itemId) &&
            ItemPrices.TryGetValue(itemId, out var lessLethalPrice))
        {
            return (int) (lessLethalPrice * LessLethalVendDiscount);
        }

        if (ItemPrices.TryGetValue(itemId, out var itemPrice))
            return itemPrice;

        if (PackPrices.TryGetValue(packId, out var packPrice))
            return packPrice;

        // Fallback for packs without a price table.
        if (itemId.StartsWith("Clothing", StringComparison.Ordinal) ||
            EntityPrototypeHelpers.HasComponent<ClothingComponent>(itemId, PrototypeManager, _componentFactory))
            return ClothingFallbackPrice;

        if (itemId.StartsWith("Food", StringComparison.Ordinal) || itemId.StartsWith("Drink", StringComparison.Ordinal))
            return ConsumableFallbackPrice;

        return DefaultVendPrice;
    }

    public bool IsTypanMachine(EntityUid machine)
    {
        return _station.GetOwningStation(machine) is { } station && HasComp<TypanStationComponent>(station);
    }

    /// <summary>
    /// Trade post and outpost vending machines charge credits even for packs that are free on stations.
    /// Late-join outposts (trademall, expedition lodge, NFSD outpost) are marked with LateJoinOutpostComponent.
    /// </summary>
    private bool IsTradePostMachine(EntityUid machine)
    {
        return Transform(machine).GridUid is { } grid &&
               (HasComp<AdventurerOutpostComponent>(grid) ||
                HasComp<TradeStationComponent>(grid) ||
                HasComp<LateJoinOutpostComponent>(grid));
    }

    public override void AuthorizedVend(EntityUid uid, EntityUid sender, InventoryType type, string itemId, VendingMachineComponent component)
    {
        if (!IsAuthorized(uid, sender, component))
            return;

        if (!_interaction.InRangeUnobstructed(sender, uid))
            return;

        var entry = ValidateVend(uid, type, itemId, sender, component);
        if (entry == null)
            return;

        var price = GetVendPrice(component.PackPrototypeId, entry.ID, uid);
        if (price <= 0)
        {
            TryEjectVendorItem(uid, type, itemId, component.CanShoot, sender, component);
            return;
        }

        // Payment is charged asynchronously; everything that can change in the meantime is re-checked in the deliver callback.
        _payroll.TryPurchase(sender, price, () => DeliverPaidVend(uid, sender, type, itemId));
    }

    private bool DeliverPaidVend(EntityUid uid, EntityUid sender, InventoryType type, string itemId)
    {
        if (!Exists(uid) || !Exists(sender) || !TryComp<VendingMachineComponent>(uid, out var component))
            return false;

        if (!_interaction.InRangeUnobstructed(sender, uid) || !IsAuthorized(uid, sender, component, notify: false))
            return false;

        return TryEjectVendorItem(uid, type, itemId, component.CanShoot, sender, component, notify: false);
    }
}
