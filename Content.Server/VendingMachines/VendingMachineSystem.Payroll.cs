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

    public const int DefaultVendPrice = 150;

    private const int ClothingFallbackPrice = 120;
    private const int ConsumableFallbackPrice = 100;

    // Per-item prices. Weapons, ammunition, tools and other goods whose value differs from the
    // rest of the pack are listed explicitly so one machine can have a range of prices.
    // Weapons stay tiered by lethality: pistols and less-lethal gear are cheaper, long guns cost more.
    private static readonly Dictionary<string, int> ItemPrices = new()
    {
        // Lethal firearms
        ["WeaponPistolMk58"] = 1500,
        ["WeaponPistolViper"] = 1800,
        ["WeaponPistolCobra"] = 2000,
        ["WeaponRevolverDeckard"] = 2000,
        ["WeaponRevolverInspector"] = 2500,
        ["WeaponLaserGun"] = 3500,
        ["WeaponLaserCarbine"] = 5000,
        ["WeaponShotgunDoubleBarreled"] = 2500,
        ["WeaponShotgunKammerer"] = 4000,
        ["WeaponShotgunEnforcer"] = 6000,
        ["WeaponRifleLecter"] = 5000,
        ["WeaponRifleEstoc"] = 6500,
        ["WeaponRifleDragunov"] = 8000,

        // Lethal ammunition and magazines
        ["MagazineBoxPistol"] = 1000,
        ["MagazineBoxRifle"] = 1200,
        ["MagazineBoxMagnum"] = 900,
        ["MagazineBoxCaselessRifle"] = 1000,
        ["MagazineBoxLightRifleBig"] = 1100,
        ["BoxLethalshot"] = 1000,
        ["MagazinePistol"] = 400,
        ["MagazinePistolEmpty"] = 150,
        ["MagazineRifle"] = 500,
        ["MagazineRifleEmpty"] = 200,
        ["MagazineShotgun"] = 500,
        ["MagazineShotgunBeanbag"] = 400,
        ["SpeedLoaderPistol"] = 250,
        ["SpeedLoaderMagnum"] = 300,

        // Ship turret ammunition
        ["MiniShuttleMachineGunAmmo"] = 1200,
        ["MiniShuttleLaserAmmo"] = 1500,
        ["MiniShuttleIonAmmo"] = 2000,
        ["MiniShuttleAutocannonAmmo"] = 2000,
        ["MiniShuttleRailgunAmmo"] = 5000,
        ["MiniShuttleRocketAmmo"] = 3000,
        // Ordinary grenade cartridges for hand and ship grenade launchers.
        ["MagazineGrenadeFrag"] = 2500,
        ["MagazineGrenadeBlast"] = 3000,
        ["MagazineGrenadeEMP"] = 3000,
        ["MagazineGrenadeFlash"] = 2000,
        ["MagazineGrenadeBaton"] = 2000,

        // Practice and less-lethal ammunition
        ["MagazineBoxPistolPractice"] = 250,
        ["MagazineBoxRiflePractice"] = 300,
        ["MagazineBoxMagnumPractice"] = 200,
        ["MagazineBoxCaselessRiflePractice"] = 250,
        ["MagazineBoxLightRiflePractice"] = 300,
        ["BoxShotgunPractice"] = 250,
        ["MagazinePistolPractice"] = 100,
        ["MagazineRiflePractice"] = 150,
        ["SpeedLoaderPistolPractice"] = 100,
        ["SpeedLoaderMagnumPractice"] = 100,
        ["SpeedLoaderPistolRubber"] = 150,
        ["SpeedLoaderMagnumRubber"] = 200,
        ["BoxCartridgeCap"] = 100,
        ["BoxDarts"] = 150,
        ["BoxDonkSoftBox"] = 150,
        ["TargetDarts"] = 100,

        // Less-lethal weapons, security tools and bounty hunter gear
        ["Flash"] = 300,
        ["FlashlightSeclite"] = 250,
        ["Stunbaton"] = 1000,
        ["WeaponDisabler"] = 900,
        ["WeaponDisablerSEC"] = 1000,
        ["WeaponDisablerPractice"] = 300,
        ["WeaponDisablerSMG"] = 1500,
        ["WeaponRifleFoam"] = 500,
        ["WeaponLaserCarbinePractice"] = 400,
        ["WeaponShotgunDoubleBarreledRubber"] = 1200,
        ["FoamCrossbow"] = 200,
        ["RevolverCapGun"] = 100,
        ["RiotShield"] = 500,
        ["RiotBulletShield"] = 600,
        ["RiotLaserShield"] = 700,
        ["ThrowingKnife"] = 200,
        ["CombatKnife"] = 500,
        ["PolymerBaton"] = 500,
        ["SpearTelescopic"] = 500,
        ["BolaEnergy"] = 250,
        ["PepperSpray"] = 200,
        ["SurvivalKnife"] = 350,
        ["ClothingHandsKnuckleDusters"] = 300,
        ["SecurityWhistle"] = 200,
        ["Handcuffs"] = 200,
        ["Zipties"] = 100,
        ["PanicButton"] = 250,
        ["SecHypo"] = 700,
        ["RadioHandheldSecurity"] = 250,
        ["GrenadeFlashBang"] = 200,
        ["TearGasGrenade"] = 200,
        ["ClusterBangFull"] = 250,
        ["GrenadeStinger"] = 200,
        ["WeaponMeleeNeedle"] = 200,
        ["WeaponFlareGunSecurity"] = 400,
        ["SarinGasGrenade"] = 500,
        ["CartridgeEpinephrine"] = 200,
        ["CartridgeSaline"] = 150,
        ["CartridgeBicaridine"] = 200,
        ["CartridgeDermaline"] = 200,
        ["BoxFolderClipboard"] = 80,
        ["BoxForensicPad"] = 150,
        ["ClothingBeltMilitaryWebbing"] = 250,
        ["ClothingEyesGlassesMercenary"] = 200,
        ["ClothingEyesGlassesNoir"] = 200,
        ["ClothingEyesGlassesSunglasses"] = 150,
        ["ClothingHeadHatDetGadget"] = 300,
        ["ClothingShoesBootsCombat"] = 200,
        ["ClothingShoesBootsJack"] = 200,
        ["ClothingUniformJumpsuitMercenary"] = 150,
        ["ForensicScanner"] = 500,
        ["LogProbeCartridge"] = 400,
        ["PinpointerUniversal"] = 500,

        // EVA, salvage and exploration equipment
        ["ClothingHeadHelmetEVA"] = 400,
        ["ClothingMaskGas"] = 100,
        ["ClothingOuterCoatBomber"] = 250,
        ["ClothingOuterHardsuitSpatio"] = 2500,
        ["ClothingShoesBootsMag"] = 800,
        ["EncryptionKeyCargo"] = 200,
        ["EncryptionKeyCommon"] = 200,
        ["EncryptionKeyEngineering"] = 200,
        ["EncryptionKeyMedical"] = 200,
        ["EncryptionKeyScience"] = 200,
        ["HandHeldMassScanner"] = 250,
        ["JetpackMiniFilled"] = 1200,
        ["RadioHandheld"] = 150,
        ["Crowbar"] = 150,
        ["Pickaxe"] = 250,
        ["OreBag"] = 150,
        ["Flare"] = 40,
        ["FlashlightLantern"] = 100,
        ["HandheldGPSBasic"] = 200,
        ["WeaponGrapplingGun"] = 1000,
        ["WeaponProtoKineticAccelerator"] = 2000,
        ["SeismicCharge"] = 200,
        ["FultonBeacon"] = 150,
        ["Fulton"] = 60,
        ["PlushieCarp"] = 150,

        // Fuel and life support
        ["AmeJar"] = 1000,
        ["JugWeldingFuel"] = 250,
        ["WeldingFuelTankFull"] = 700,
        ["DoubleEmergencyNitrogenTankFilled"] = 500,
        ["DoubleEmergencyOxygenTankFilled"] = 500,
        ["NitrogenTankFilled"] = 350,
        ["OxygenTankFilled"] = 350,

        // Medical supplies
        ["Bloodpack"] = 200,
        ["BodyBagFolded"] = 100,
        ["BoxFolderWhite"] = 50,
        ["Brutepack"] = 100,
        ["ClothingEyesEyepatchHudMedical"] = 450,
        ["ClothingEyesHudMedical"] = 350,
        ["EmergencyMedipen"] = 200,
        ["Gauze"] = 50,
        ["HandheldHealthAnalyzer"] = 250,
        ["Ointment"] = 50,
        ["WehMedipen"] = 250,
        ["BikeHornImplanter"] = 500,
        ["LightImplanter"] = 500,
        ["SadTromboneImplanter"] = 500,
        ["TrackingImplanter"] = 1000,
        ["MedTekCartridge"] = 800,

        // Flatpack machines
        ["AmePartFlatpack"] = 6000,
        ["CrewMonitoringComputerFlatpack"] = 2500,
        ["CrewMonitoringServerFlatpack"] = 4000,
        ["FaxMachineFlatpack"] = 1500,
        ["GyroscopeFlatpack"] = 5000,
        ["HoverbikeFlatpack"] = 15000,
        ["HydroponicsTrayFlatpack"] = 2500,
        ["MaterialSiloFlatpack"] = 6000,
        ["MedicalBiofabricatorFlatpack"] = 8000,
        ["MedicalScannerFlatpack"] = 7000,
        ["MiniShuttleMachineGunFlatpack"] = 10000,
        ["MiniShuttleLaserFlatpack"] = 12000,
        ["MiniShuttleHarpoonFlatpack"] = 12000,
        ["NFHolopadShipFlatpack"] = 6000,
        ["PrinterDocFlatpack"] = 1500,
        ["ResearchComputerFlatpack"] = 3000,
        ["ShredderFlatpack"] = 1500,
        ["SlotMachineFlatpack"] = 3000,
        ["SolarAssemblyFlatpack"] = 2500,
        ["SpaceHeaterFlatpack"] = 1200,
        ["StationBeaconPart"] = 500,
        ["TeslaCoilFlatpack"] = 4000,
        ["TeslaGroundingRodFlatpack"] = 2000,
        ["ThrusterFlatpack"] = 6000,
        ["ThrusterTier2Flatpack"] = 20000,
        ["ThrusterTier3Flatpack"] = 45000,

        // Engineering, tools and electronics
        ["ClothingEyesGlassesMeson"] = 400,
        ["ClothingEyesGlassesThermal"] = 1000,
        ["ClothingHandsGlovesColorYellow"] = 200,
        ["ClothingHeadHatCone"] = 50,
        ["ClothingHeadHatWelding"] = 150,
        ["ConstructionBag"] = 250,
        ["CrowbarYellow"] = 150,
        ["DoorElectronics"] = 250,
        ["DrinkBeerCan"] = 60,
        ["GeigerCounter"] = 200,
        ["InflatableDoorStack"] = 150,
        ["InflatableWallStack"] = 100,
        ["Multitool"] = 200,
        ["PowerCellMedium"] = 300,
        ["CowToolboxFilled"] = 800,
        ["Beaker"] = 100,
        ["CableApcStack"] = 100,
        ["CableHVStack"] = 100,
        ["CableMVStack"] = 100,
        ["CapacitorStockPart"] = 50,
        ["Igniter"] = 50,
        ["MatterBinStockPart"] = 50,
        ["MicroManipulatorStockPart"] = 50,
        ["PowerCellSmallPrinted"] = 100,
        ["RemoteSignaller"] = 100,
        ["Screwdriver"] = 100,
        ["Wirecutter"] = 100,
        ["LeftArmBorg"] = 500,
        ["ProximitySensor"] = 100,
        ["AppraisalTool"] = 200,
        ["ClothingBeltUtility"] = 200,
        ["GasAnalyzer"] = 200,
        ["NetworkConfigurator"] = 250,
        ["SprayPainter"] = 200,
        ["SprayPainterAmmo"] = 50,
        ["trayScanner"] = 100,
        ["Welder"] = 200,
        ["Wrench"] = 100,

        // Stationery and office supplies
        ["BoxPaper"] = 80,
        ["Envelope"] = 60,
        ["BoxEnvelope"] = 60,
        ["LuxuryPen"] = 200,
        ["Paper"] = 30,
        ["PaperCaptainsThoughts"] = 200,
        ["PaperOffice"] = 60,
        ["ParcelWrap"] = 80,
        ["Pen"] = 50,
        ["AccessConfigurator"] = 500,
        ["BoxFolderBlue"] = 100,
        ["BoxFolderGreen"] = 100,
        ["BoxFolderRed"] = 100,
        ["BoxFolderYellow"] = 100,
        ["BrbSign"] = 150,
        ["ClothingHeadsetGrey"] = 150,
        ["DeskBell"] = 150,
        ["EncryptionKeyCommand"] = 300,
        ["EncryptionKeySecurity"] = 200,
        ["EncryptionKeyService"] = 150,
        ["HandLabeler"] = 150,
        ["PilotPDA"] = 300,
        ["DetectivePDA"] = 300,
        ["PrisonerIDCard"] = 100,
        ["RubberStampApproved"] = 200,
        ["RubberStampCaptain"] = 200,
        ["RubberStampDenied"] = 200,
        ["BalloonNT"] = 50,

        // NFSD outpost clothing and equipment (NfsdDrobe, NfsdTech)
        ["ClothingOuterHardsuitSecurity"] = 3000,
        ["ClothingHeadHelmetHardsuitSecurity"] = 1500,
        ["ClothingOuterArmorBasic"] = 700,
        ["ClothingOuterArmorBulletproof"] = 1000,
        ["ClothingOuterArmorReflective"] = 1000,
        ["ClothingOuterArmorRiot"] = 1000,
        ["ClothingOuterArmorVeteranSecurity"] = 1400,
        ["ClothingOuterVestArmorSec"] = 500,
        ["ClothingBackpackDuffelSecurity"] = 200,
        ["ClothingBackpackMessengerSecurity"] = 200,
        ["ClothingBackpackSatchelSecurity"] = 200,
        ["ClothingBackpackSecurity"] = 200,
        ["ClothingBeltSecurity"] = 200,
        ["ClothingBeltSecurityWebbing"] = 250,
        ["ClothingEyesBlindfold"] = 50,
        ["ClothingEyesGlassesSecurity"] = 300,
        ["ClothingEyesHudSecurity"] = 400,
        ["ClothingEyesEyepatchHudSecurity"] = 500,
        ["ClothingHandsGlovesCombat"] = 200,
        ["ClothingHeadHatBeretHoS"] = 200,
        ["ClothingHeadHatBeretSecurity"] = 200,
        ["ClothingHeadHatBeretWarden"] = 200,
        ["ClothingHeadHatSecurityTrooper"] = 200,
        ["ClothingHeadsetSecurity"] = 200,
        ["ClothingMaskGasSecurity"] = 200,
        ["ClothingUniformJumpskirtSec"] = 150,
        ["ClothingUniformJumpskirtSecGrey"] = 150,
        ["ClothingUniformJumpsuitSec"] = 150,
        ["ClothingUniformJumpsuitSecBlue"] = 150,
        ["ClothingUniformJumpsuitSecGrey"] = 150,
        ["ClothingUniformJumpskirtOfLife"] = 500,
        ["CrowbarRed"] = 150,
        ["Tourniquet"] = 100,

        // Booze-O-Mat drinks and bar tools
        ["DrinkVacuumFlask"] = 300,
        ["DrinkFlaskBar"] = 300,
        ["DrinkShaker"] = 250,
        ["DrinkJigger"] = 150,
        ["DrinkIceBucket"] = 200,
        ["BarSpoon"] = 150,
        ["CustomDrinkJug"] = 300,
        ["DrinkBeerBottleFull"] = 150,
        ["DrinkAleBottleFull"] = 150,
        ["DrinkWineCan"] = 80,
        ["DrinkEnergyDrinkCan"] = 80,
        ["DrinkSodaWaterCan"] = 60,
        ["DrinkSolDryCan"] = 60,
        ["DrinkTonicWaterCan"] = 60,
        ["DrinkColaBottleFull"] = 100,
        ["DrinkSpaceMountainWindBottleFull"] = 100,
        ["DrinkSpaceUpBottleFull"] = 100,
        ["DrinkCoconutWaterCarton"] = 100,
        ["DrinkMilkCarton"] = 100,
        ["DrinkCreamCarton"] = 100,
        ["DrinkJuiceLimeCarton"] = 100,
        ["DrinkJuiceLemonCarton"] = 100,
        ["DrinkJuicePineappleCarton"] = 100,
        ["DrinkJuiceAppleCarton"] = 100,
        ["DrinkJuiceOrangeCarton"] = 100,
        ["DrinkJuiceTomatoCarton"] = 100,
        ["DrinkCampariBottleFull"] = 350,
        ["DrinkAbsintheBottleFull"] = 500,
        ["DrinkBlueCuracaoBottleFull"] = 300,
        ["DrinkCognacBottleFull"] = 450,
        ["DrinkGinBottleFull"] = 350,
        ["DrinkGildlagerBottleFull"] = 500,
        ["DrinkGrenadineBottleFull"] = 200,
        ["DrinkCoffeeLiqueurBottleFull"] = 300,
        ["DrinkMelonLiquorBottleFull"] = 300,
        ["DrinkPatronBottleFull"] = 500,
        ["DrinkRumBottleFull"] = 350,
        ["DrinkTequilaBottleFull"] = 350,
        ["DrinkVermouthBottleFull"] = 300,
        ["DrinkVodkaBottleFull"] = 350,
        ["DrinkWhiskeyBottleFull"] = 400,
        ["DrinkWineBottleFull"] = 300,
        ["DrinkChampagneBottleFull"] = 600,
        ["DrinkSakeBottleFull"] = 300,
        ["ChemistryBottleEthanol"] = 400,
        ["DrinkBottleOfNothingFull"] = 500,
        ["DrinkPoisonWinebottleFull"] = 500,

        // ChemVend extras
        ["DrinkLithiumFlask"] = 250,
        ["StrangePill"] = 150,
        ["ChemistryBottleToxin"] = 250,
        ["ChemistryBottleLead"] = 250,
        ["VestineChemistryVial"] = 500,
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
        ["ClothesMateInventory"] = 120,
        ["WinterDrobeInventory"] = 150,
        ["PrideDrobeInventory"] = 200,
        ["AutoDrobeInventory"] = 150,
        ["MagiVendInventory"] = 200,
        ["CuddlyCritterVendInventory"] = 150,
        ["PottedPlantVendInventory"] = 150,
        ["AutoTuneVendInventory"] = 250,

        // Drinks
        ["RobustSoftdrinksInventory"] = 40,
        ["BodaInventory"] = 40,
        ["PwrGameInventory"] = 40,
        ["ShamblersJuiceInventory"] = 40,
        ["StarkistInventory"] = 40,
        ["SpaceUpInventory"] = 40,
        ["SodaInventory"] = 40,
        ["DrGibbInventory"] = 40,
        ["SmiteInventory"] = 40,
        ["HotDrinksMachineInventory"] = 80,
        ["BoozeOMatInventory"] = 100,

        // Food, snacks and sweets
        ["CondimentInventory"] = 30,
        ["SweetToofInventory"] = 60,
        ["ChangInventory"] = 80,
        ["DiscountDansInventory"] = 80,
        ["SolsnackInventory"] = 80,
        ["GetmoreChocolateCorpInventory"] = 80,
        ["SustenanceInventory"] = 80,
        ["WeebVendInventory"] = 80,
        ["FitnessVendInventory"] = 100,
        ["DonutInventory"] = 100,
        ["HotfoodInventory"] = 120,

        // Tobacco, entertainment and miscellaneous
        ["GoodCleanFunInventory"] = 60,
        ["CigaretteMachineInventory"] = 60,
        ["CigaretteMachineInventoryDeluxe"] = 80,
        ["VendomatInventory"] = 100,
        ["VendomatPOIInventory"] = 100,

        // Trade post machines and their packs
        ["FlatpackVendInventory"] = 1500,
        ["ExpeditionaryFlatpackVendInventory"] = 1500,
        ["EngiVendPOIInventory"] = 150,
        ["YouToolPOIInventory"] = 100,
        ["TankDispenserEVAPOIInventory"] = 400,
        ["CiviMedVendInventory"] = 150,
        ["MailVendInventory"] = 50,
        ["VendingMachineFuelVendInventory"] = 400,
        ["NfsdDrobeInventory"] = 150,
        ["NfsdTechInventory"] = 250,
        ["NFPTechNfsdInventory"] = 100,
        ["NFPTechInventory"] = 100,
        ["AstroVendPOIInventory"] = 300,
        ["AstroVendInventory"] = 300,
        ["BountyVendPOIInventory"] = 150,
        ["BountyVendInventory"] = 150,
        ["LessLethalVendPOIInventory"] = 250,
        ["LessLethalVendInventory"] = 250,
        ["NonLethalVendInventory"] = 150,
        ["PickNPackPOIInventory"] = 250,
        ["PickNPackInventory"] = 250,
        ["WeaponryWorksVendPOIInventory"] = 250,
        ["WeaponryWorksVendInventory"] = 250,
        ["SalvageEquipmentInventory"] = 200,

        // Exempt department packs that can still be bought on trade posts
        ["CargoDrobeInventory"] = 120,
        ["JaniDrobeInventory"] = 120,
        ["DinnerwareInventory"] = 100,
        ["RoboticsInventory"] = 250,
        ["SecTechInventory"] = 300,
        ["ChemVendInventory"] = 300,
        ["DetDrobeInventory"] = 150,
        ["LawDrobeInventory"] = 150,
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
    /// Late-join outposts (trademall, expedition lodge, NFSD outpost) are marked with LateJoinOutpostComponent;
    /// the pirate cove is marked with PirateOutpostComponent.
    /// </summary>
    private bool IsTradePostMachine(EntityUid machine)
    {
        return Transform(machine).GridUid is { } grid &&
               (HasComp<AdventurerOutpostComponent>(grid) ||
                HasComp<TradeStationComponent>(grid) ||
                HasComp<LateJoinOutpostComponent>(grid) ||
                HasComp<PirateOutpostComponent>(grid));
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
