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
    // Weapons stay tiered by lethality: pistols and less-lethal gear are affordable, long guns cost
    // several shifts' pay.
    private static readonly Dictionary<string, int> ItemPrices = new()
    {
        // Lethal firearms
        ["WeaponPistolMk58"] = 5000,
        ["WeaponPistolViper"] = 6000,
        ["WeaponPistolCobra"] = 7000,
        ["WeaponRevolverDeckard"] = 7000,
        ["WeaponRevolverInspector"] = 9000,
        ["WeaponLaserGun"] = 12000,
        ["WeaponLaserCarbine"] = 20000,
        ["WeaponShotgunDoubleBarreled"] = 8000,
        ["WeaponShotgunKammerer"] = 14000,
        ["WeaponShotgunEnforcer"] = 22000,
        ["WeaponRifleLecter"] = 20000,
        ["WeaponRifleEstoc"] = 28000,
        ["WeaponRifleDragunov"] = 35000,

        // Lethal ammunition and magazines
        ["MagazineBoxPistol"] = 3500,
        ["MagazineBoxRifle"] = 4500,
        ["MagazineBoxMagnum"] = 3000,
        ["MagazineBoxCaselessRifle"] = 3500,
        ["MagazineBoxLightRifleBig"] = 4000,
        ["BoxLethalshot"] = 4500,
        ["MagazinePistol"] = 1200,
        ["MagazinePistolEmpty"] = 300,
        ["MagazineRifle"] = 1800,
        ["MagazineRifleEmpty"] = 400,
        ["MagazineShotgun"] = 1800,
        ["MagazineShotgunBeanbag"] = 1500,
        ["SpeedLoaderPistol"] = 800,
        ["SpeedLoaderMagnum"] = 1000,

        // Ship turret ammunition
        ["MiniShuttleMachineGunAmmo"] = 1200,
        ["MiniShuttleLaserAmmo"] = 1500,
        ["MiniShuttleIonAmmo"] = 2000,
        ["MiniShuttleGrenadeAmmo"] = 2500,
        ["MiniShuttleAutocannonAmmo"] = 2000,
        ["MiniShuttleRailgunAmmo"] = 5000,
        ["MiniShuttleRocketAmmo"] = 3000,

        // Practice and less-lethal ammunition
        ["MagazineBoxPistolPractice"] = 600,
        ["MagazineBoxRiflePractice"] = 700,
        ["MagazineBoxMagnumPractice"] = 500,
        ["MagazineBoxCaselessRiflePractice"] = 600,
        ["MagazineBoxLightRiflePractice"] = 700,
        ["BoxShotgunPractice"] = 700,
        ["MagazinePistolPractice"] = 250,
        ["MagazineRiflePractice"] = 300,
        ["SpeedLoaderPistolPractice"] = 150,
        ["SpeedLoaderMagnumPractice"] = 200,
        ["SpeedLoaderPistolRubber"] = 500,
        ["SpeedLoaderMagnumRubber"] = 600,
        ["BoxCartridgeCap"] = 100,
        ["BoxDarts"] = 150,
        ["BoxDonkSoftBox"] = 150,
        ["TargetDarts"] = 100,

        // Less-lethal weapons, security tools and bounty hunter gear
        ["Flash"] = 300,
        ["FlashlightSeclite"] = 400,
        ["Stunbaton"] = 1000,
        ["WeaponDisabler"] = 1500,
        ["WeaponDisablerSEC"] = 1800,
        ["WeaponDisablerPractice"] = 300,
        ["WeaponDisablerSMG"] = 2500,
        ["WeaponRifleFoam"] = 500,
        ["WeaponLaserCarbinePractice"] = 400,
        ["WeaponShotgunDoubleBarreledRubber"] = 2500,
        ["FoamCrossbow"] = 400,
        ["RevolverCapGun"] = 200,
        ["RiotShield"] = 800,
        ["RiotBulletShield"] = 1000,
        ["RiotLaserShield"] = 1200,
        ["ThrowingKnife"] = 400,
        ["CombatKnife"] = 800,
        ["PolymerBaton"] = 800,
        ["SpearTelescopic"] = 1000,
        ["BolaEnergy"] = 500,
        ["PepperSpray"] = 300,
        ["SurvivalKnife"] = 600,
        ["ClothingHandsKnuckleDusters"] = 600,
        ["SecurityWhistle"] = 200,
        ["Handcuffs"] = 400,
        ["Zipties"] = 200,
        ["PanicButton"] = 500,
        ["SecHypo"] = 1500,
        ["RadioHandheldSecurity"] = 500,
        ["GrenadeFlashBang"] = 300,
        ["TearGasGrenade"] = 400,
        ["ClusterBangFull"] = 500,
        ["GrenadeStinger"] = 400,
        ["WeaponMeleeNeedle"] = 400,
        ["WeaponFlareGunSecurity"] = 800,
        ["SarinGasGrenade"] = 1000,
        ["CartridgeEpinephrine"] = 400,
        ["CartridgeSaline"] = 300,
        ["CartridgeBicaridine"] = 400,
        ["CartridgeDermaline"] = 400,
        ["BoxFolderClipboard"] = 150,
        ["BoxForensicPad"] = 300,
        ["ClothingBeltMilitaryWebbing"] = 600,
        ["ClothingEyesGlassesMercenary"] = 500,
        ["ClothingEyesGlassesNoir"] = 400,
        ["ClothingEyesGlassesSunglasses"] = 300,
        ["ClothingHeadHatDetGadget"] = 800,
        ["ClothingShoesBootsCombat"] = 400,
        ["ClothingShoesBootsJack"] = 350,
        ["ClothingUniformJumpsuitMercenary"] = 300,
        ["ForensicScanner"] = 1500,
        ["LogProbeCartridge"] = 1200,
        ["PinpointerUniversal"] = 1500,

        // EVA, salvage and exploration equipment
        ["ClothingHeadHelmetEVA"] = 1200,
        ["ClothingMaskGas"] = 250,
        ["ClothingOuterCoatBomber"] = 700,
        ["ClothingOuterHardsuitSpatio"] = 6000,
        ["ClothingShoesBootsMag"] = 2500,
        ["EncryptionKeyCargo"] = 800,
        ["EncryptionKeyCommon"] = 800,
        ["EncryptionKeyEngineering"] = 800,
        ["EncryptionKeyMedical"] = 800,
        ["EncryptionKeyScience"] = 800,
        ["HandHeldMassScanner"] = 1000,
        ["JetpackMiniFilled"] = 3500,
        ["RadioHandheld"] = 400,
        ["Crowbar"] = 500,
        ["Pickaxe"] = 800,
        ["OreBag"] = 400,
        ["Flare"] = 80,
        ["FlashlightLantern"] = 300,
        ["HandheldGPSBasic"] = 500,
        ["WeaponGrapplingGun"] = 2500,
        ["WeaponProtoKineticAccelerator"] = 5000,
        ["SeismicCharge"] = 600,
        ["FultonBeacon"] = 400,
        ["Fulton"] = 150,
        ["PlushieCarp"] = 300,

        // Fuel and life support
        ["AmeJar"] = 2500,
        ["JugWeldingFuel"] = 800,
        ["WeldingFuelTankFull"] = 2000,
        ["DoubleEmergencyNitrogenTankFilled"] = 1500,
        ["DoubleEmergencyOxygenTankFilled"] = 1500,
        ["NitrogenTankFilled"] = 1000,
        ["OxygenTankFilled"] = 1000,

        // Medical supplies
        ["Bloodpack"] = 400,
        ["BodyBagFolded"] = 200,
        ["BoxFolderWhite"] = 100,
        ["Brutepack"] = 150,
        ["ClothingEyesEyepatchHudMedical"] = 1200,
        ["ClothingEyesHudMedical"] = 900,
        ["EmergencyMedipen"] = 350,
        ["Gauze"] = 100,
        ["HandheldHealthAnalyzer"] = 800,
        ["Ointment"] = 100,
        ["WehMedipen"] = 500,
        ["BikeHornImplanter"] = 1200,
        ["LightImplanter"] = 1000,
        ["SadTromboneImplanter"] = 1200,
        ["TrackingImplanter"] = 3000,
        ["MedTekCartridge"] = 2500,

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
        ["ClothingEyesGlassesMeson"] = 1200,
        ["ClothingEyesGlassesThermal"] = 3000,
        ["ClothingHandsGlovesColorYellow"] = 400,
        ["ClothingHeadHatCone"] = 100,
        ["ClothingHeadHatWelding"] = 300,
        ["ConstructionBag"] = 800,
        ["CrowbarYellow"] = 500,
        ["DoorElectronics"] = 500,
        ["DrinkBeerCan"] = 60,
        ["GeigerCounter"] = 800,
        ["InflatableDoorStack"] = 300,
        ["InflatableWallStack"] = 200,
        ["Multitool"] = 400,
        ["PowerCellMedium"] = 800,
        ["CowToolboxFilled"] = 2000,
        ["Beaker"] = 200,
        ["CableApcStack"] = 200,
        ["CableHVStack"] = 250,
        ["CableMVStack"] = 220,
        ["CapacitorStockPart"] = 100,
        ["Igniter"] = 100,
        ["MatterBinStockPart"] = 100,
        ["MicroManipulatorStockPart"] = 100,
        ["PowerCellSmallPrinted"] = 200,
        ["RemoteSignaller"] = 150,
        ["Screwdriver"] = 150,
        ["Wirecutter"] = 150,
        ["LeftArmBorg"] = 1000,
        ["ProximitySensor"] = 150,
        ["AppraisalTool"] = 500,
        ["ClothingBeltUtility"] = 600,
        ["GasAnalyzer"] = 600,
        ["NetworkConfigurator"] = 700,
        ["SprayPainter"] = 400,
        ["SprayPainterAmmo"] = 100,
        ["trayScanner"] = 150,
        ["Welder"] = 500,
        ["Wrench"] = 200,

        // Stationery and office supplies
        ["BoxPaper"] = 150,
        ["Envelope"] = 60,
        ["BoxEnvelope"] = 60,
        ["LuxuryPen"] = 500,
        ["Paper"] = 30,
        ["PaperCaptainsThoughts"] = 500,
        ["PaperOffice"] = 60,
        ["ParcelWrap"] = 80,
        ["Pen"] = 50,
        ["AccessConfigurator"] = 1500,
        ["BoxFolderBlue"] = 100,
        ["BoxFolderGreen"] = 100,
        ["BoxFolderRed"] = 100,
        ["BoxFolderYellow"] = 100,
        ["BrbSign"] = 150,
        ["ClothingHeadsetGrey"] = 300,
        ["DeskBell"] = 150,
        ["EncryptionKeyCommand"] = 1000,
        ["EncryptionKeySecurity"] = 800,
        ["EncryptionKeyService"] = 500,
        ["HandLabeler"] = 400,
        ["PilotPDA"] = 600,
        ["DetectivePDA"] = 600,
        ["PrisonerIDCard"] = 200,
        ["RubberStampApproved"] = 200,
        ["RubberStampCaptain"] = 200,
        ["RubberStampDenied"] = 200,
        ["BalloonNT"] = 100,

        // NFSD outpost clothing and equipment (NfsdDrobe, NfsdTech)
        ["ClothingOuterHardsuitSecurity"] = 6000,
        ["ClothingHeadHelmetHardsuitSecurity"] = 4000,
        ["ClothingOuterArmorBasic"] = 1500,
        ["ClothingOuterArmorBulletproof"] = 2200,
        ["ClothingOuterArmorReflective"] = 2500,
        ["ClothingOuterArmorRiot"] = 2500,
        ["ClothingOuterArmorVeteranSecurity"] = 3000,
        ["ClothingOuterVestArmorSec"] = 1200,
        ["ClothingBackpackDuffelSecurity"] = 400,
        ["ClothingBackpackMessengerSecurity"] = 400,
        ["ClothingBackpackSatchelSecurity"] = 400,
        ["ClothingBackpackSecurity"] = 400,
        ["ClothingBeltSecurity"] = 400,
        ["ClothingBeltSecurityWebbing"] = 500,
        ["ClothingEyesBlindfold"] = 100,
        ["ClothingEyesGlassesSecurity"] = 600,
        ["ClothingEyesHudSecurity"] = 800,
        ["ClothingEyesEyepatchHudSecurity"] = 1000,
        ["ClothingHandsGlovesCombat"] = 400,
        ["ClothingHeadHatBeretHoS"] = 400,
        ["ClothingHeadHatBeretSecurity"] = 350,
        ["ClothingHeadHatBeretWarden"] = 400,
        ["ClothingHeadHatSecurityTrooper"] = 400,
        ["ClothingHeadsetSecurity"] = 400,
        ["ClothingMaskGasSecurity"] = 200,
        ["ClothingUniformJumpskirtSec"] = 300,
        ["ClothingUniformJumpskirtSecGrey"] = 300,
        ["ClothingUniformJumpsuitSec"] = 300,
        ["ClothingUniformJumpsuitSecBlue"] = 300,
        ["ClothingUniformJumpsuitSecGrey"] = 300,
        ["ClothingUniformJumpskirtOfLife"] = 1000,
        ["CrowbarRed"] = 500,
        ["Tourniquet"] = 150,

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
        ["DrinkLithiumFlask"] = 500,
        ["StrangePill"] = 300,
        ["ChemistryBottleToxin"] = 500,
        ["ChemistryBottleLead"] = 500,
        ["VestineChemistryVial"] = 1000,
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
        ["AutoDrobeInventory"] = 250,
        ["MagiVendInventory"] = 400,
        ["CuddlyCritterVendInventory"] = 150,
        ["PottedPlantVendInventory"] = 400,
        ["AutoTuneVendInventory"] = 700,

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
        ["HotDrinksMachineInventory"] = 150,
        ["BoozeOMatInventory"] = 120,

        // Food, snacks and sweets
        ["CondimentInventory"] = 30,
        ["SweetToofInventory"] = 100,
        ["ChangInventory"] = 120,
        ["DiscountDansInventory"] = 120,
        ["SolsnackInventory"] = 120,
        ["GetmoreChocolateCorpInventory"] = 150,
        ["SustenanceInventory"] = 150,
        ["WeebVendInventory"] = 150,
        ["FitnessVendInventory"] = 180,
        ["DonutInventory"] = 200,
        ["HotfoodInventory"] = 250,

        // Tobacco, entertainment and miscellaneous
        ["GoodCleanFunInventory"] = 100,
        ["CigaretteMachineInventory"] = 120,
        ["CigaretteMachineInventoryDeluxe"] = 150,
        ["VendomatInventory"] = 200,
        ["VendomatPOIInventory"] = 200,

        // Trade post machines and their packs
        ["FlatpackVendInventory"] = 3000,
        ["ExpeditionaryFlatpackVendInventory"] = 3000,
        ["EngiVendPOIInventory"] = 400,
        ["YouToolPOIInventory"] = 300,
        ["TankDispenserEVAPOIInventory"] = 1200,
        ["CiviMedVendInventory"] = 300,
        ["MailVendInventory"] = 80,
        ["VendingMachineFuelVendInventory"] = 1000,
        ["NfsdDrobeInventory"] = 300,
        ["NfsdTechInventory"] = 500,
        ["NFPTechNfsdInventory"] = 200,
        ["NFPTechInventory"] = 200,
        ["AstroVendPOIInventory"] = 800,
        ["AstroVendInventory"] = 800,
        ["BountyVendPOIInventory"] = 300,
        ["BountyVendInventory"] = 300,
        ["LessLethalVendPOIInventory"] = 500,
        ["LessLethalVendInventory"] = 500,
        ["NonLethalVendInventory"] = 300,
        ["PickNPackPOIInventory"] = 2000,
        ["PickNPackInventory"] = 2000,
        ["WeaponryWorksVendPOIInventory"] = 2000,
        ["WeaponryWorksVendInventory"] = 2000,
        ["SalvageEquipmentInventory"] = 500,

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
