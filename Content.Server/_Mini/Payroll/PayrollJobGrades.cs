// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.Payroll;

/// <summary>
/// Hourly credits. Passengers keep bank access without wages.
/// Taipan keeps its separate TC scale.
/// </summary>
public static class PayrollJobGrades
{
    public const int DefaultHourlyRate = 7000;
    public const int CaptainHourlyRate = 14000;
    public const int CentralCommandMinHourlyRate = 20000;
    public const int CentralCommandMaxHourlyRate = 25000;
    public const int TaipanTcPerHour = 10;
    public const int TaipanTcMaxPerShift = 20;

    private static readonly Dictionary<string, int> HourlyRates = new()
    {
        // Command
        ["Captain"] = CaptainHourlyRate,
        ["HeadOfPersonnel"] = 11000,
        ["HeadOfSecurity"] = 11500,
        ["ChiefEngineer"] = 11500,
        ["ChiefMedicalOfficer"] = 11500,
        ["ResearchDirector"] = 11500,
        ["Quartermaster"] = 11000,

        // Security
        ["Warden"] = 9000,
        ["Detective"] = 8500,
        ["SecurityOfficer"] = 8000,
        ["SecurityCadet"] = 6500,
        ["Brigmedic"] = 8500,
        ["Pilot"] = 8500,
        ["WardenHelper"] = 7500,
        ["SecurityClown"] = 7000,

        // Medical
        ["MedicalDoctor"] = 8000,
        ["Surgeon"] = 9000,
        ["Paramedic"] = 8000,
        ["Chemist"] = 8500,
        ["Virologist"] = 8000,
        ["Geneticist"] = 8500,
        ["Psychologist"] = 7500,
        ["MedicalIntern"] = 6500,

        // Engineering and science
        ["StationEngineer"] = 8000,
        ["AtmosphericTechnician"] = 8500,
        ["TechnicalAssistant"] = 6500,
        ["Scientist"] = 8000,
        ["Roboticist"] = 8500,
        ["ResearchAssistant"] = 6500,

        // Cargo
        ["CargoTechnician"] = 7500,
        ["SalvageSpecialist"] = 8000,
        ["ShaftMiner"] = 8000,
        ["Bitrunner"] = 8000,

        // Service and civilian
        ["Chef"] = 7000,
        ["Botanist"] = 7000,
        ["Bartender"] = 7000,
        ["Rancher"] = 7000,
        ["CivilianPilot"] = 8000,
        ["Janitor"] = 6500,
        ["Chaplain"] = 6500,
        ["Clown"] = 6500,
        ["Mime"] = 6500,
        ["Musician"] = 6500,
        ["Librarian"] = 6500,
        ["Reporter"] = 7000,
        ["RadioHost"] = 7000,
        ["ServiceWorker"] = 6500,
        ["PartyMaker"] = 6500,
        ["Passenger"] = 0,
        ["Visitor"] = 5500,

        // Legal
        ["Lawyer"] = 8000,
        ["Magistrate"] = 10500,

        // Central Command and corporate roles
        ["BlueshieldOfficer"] = 22500,
        ["NanotrasenRepresentative"] = 22500,
        ["ChiefCentcom"] = 25000,
        ["OperatorCentcom"] = 23000,
        ["CentralCommandAssistant"] = 20000,
        ["CentralCommandOfficial"] = 24000,
        ["CentralCommandAdministrator"] = 24000,
        ["CentralCommandOfficer"] = 23000,
        ["CentralCommandOperator"] = 21000,
        ["MedicCentcom"] = 21000,
        ["SecurityOfficerCentcom"] = 21000,
        ["OfficerSpecialAssignments"] = 22000,
        ["SpecialOfficer"] = 24000,
        ["SpecialOperationsOfficer"] = 24000,
        ["Diplomat"] = 24000,
        ["GovernmentMan"] = 24000,
        ["NavyCaptain"] = 25000,
        ["NavyOfficer"] = 22000,
        ["NavyOfficerUndercover"] = 22000,
        ["NanotrasenCareerTrainer"] = 21000,
        ["CommandMaid"] = 20000,

        // Emergency response and other special roles
        ["ERTLeader"] = 24000,
        ["ERTLeaderAmber"] = 24000,
        ["ERTLeaderRed"] = 24000,
        ["ERTLeaderGamma"] = 24000,
        ["ERTSecurity"] = 22000,
        ["ERTSecurityAmber"] = 22000,
        ["ERTSecurityRed"] = 22000,
        ["ERTSecurityGamma"] = 22000,
        ["ERTMedical"] = 22000,
        ["ERTMedicalAmber"] = 22000,
        ["ERTMedicalRed"] = 22000,
        ["ERTMedicalGamma"] = 22000,
        ["ERTEngineer"] = 22000,
        ["ERTEngineerAmber"] = 22000,
        ["ERTEngineerRed"] = 22000,
        ["ERTEngineerGamma"] = 22000,
        ["ERTJanitor"] = 20000,
        ["ERTJanitorAmber"] = 20000,
        ["ERTJanitorRed"] = 20000,
        ["ERTJanitorGamma"] = 20000,
        ["ERTChaplain"] = 21000,
        ["ERTJuggernautGamma"] = 24000,
        ["CBURN"] = 22000,
        ["CBURNLeader"] = 25000,
        ["CBURNAgent"] = 22000,
        ["CBURNCommander"] = 25000,
        ["DeathSquad"] = 25000,
        ["HecuOperative"] = 22500,
        ["MercenaryCaptain"] = 22500,
        ["OuterCommander"] = 22500,
        ["Inspector"] = 21000,
        ["KatorgaFreeman"] = 5500,
        ["KatorgaMiner"] = 6000,

        // Roles that do not use a credit bank account
        ["Prisoner"] = 0,
        ["AshWalker"] = 0,
        ["Borg"] = 0,
        ["StationAi"] = 0,
        ["TypanBorg"] = 0,
        ["SyndicateHighCommander"] = 0,
        ["Conquest"] = 0,
        ["Overall"] = 0,
        ["BitrunAvatar"] = 0,
    };

    public static int GetHourlyRate(string jobId)
    {
        if (jobId.StartsWith("Typan", StringComparison.Ordinal))
            return 0;

        return HourlyRates.TryGetValue(jobId, out var rate) ? rate : DefaultHourlyRate;
    }
}
