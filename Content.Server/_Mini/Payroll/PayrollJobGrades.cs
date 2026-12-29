// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.Payroll;

/// <summary>
/// Hourly credits. Passengers keep bank access without wages.
/// Taipan keeps its separate TC scale.
/// </summary>
public static class PayrollJobGrades
{
    public const int DefaultHourlyRate = 1700;
    public const int CaptainHourlyRate = 3100;
    public const int CentralCommandMinHourlyRate = 4000;
    public const int CentralCommandMaxHourlyRate = 5000;
    public const int TaipanTcPerHour = 2;
    public const int TaipanTcMaxPerShift = 2;

    private static readonly Dictionary<string, int> HourlyRates = new()
    {
        // Command
        ["Captain"] = CaptainHourlyRate,
        ["HeadOfPersonnel"] = 2500,
        ["HeadOfSecurity"] = 2600,
        ["ChiefEngineer"] = 2600,
        ["ChiefMedicalOfficer"] = 2600,
        ["ResearchDirector"] = 2600,
        ["Quartermaster"] = 2500,

        // Security
        ["Warden"] = 2100,
        ["Detective"] = 2000,
        ["SecurityOfficer"] = 1900,
        ["SecurityCadet"] = 1600,
        ["Brigmedic"] = 2000,
        ["CivilianPilot"] = 1900,
        ["Pilot"] = 2000,
        ["WardenHelper"] = 1800,
        ["SecurityClown"] = 1700,

        // Medical
        ["MedicalDoctor"] = 1900,
        ["Surgeon"] = 2100,
        ["Paramedic"] = 1900,
        ["Chemist"] = 2000,
        ["Virologist"] = 1900,
        ["Geneticist"] = 2000,
        ["Psychologist"] = 1800,
        ["MedicalIntern"] = 1600,

        // Engineering and science
        ["StationEngineer"] = 1900,
        ["AtmosphericTechnician"] = 2000,
        ["TechnicalAssistant"] = 1600,
        ["Scientist"] = 1900,
        ["Roboticist"] = 2000,
        ["ResearchAssistant"] = 1600,

        // Cargo
        ["CargoTechnician"] = 1800,
        ["SalvageSpecialist"] = 1900,
        ["ShaftMiner"] = 1900,
        ["Bitrunner"] = 1900,

        // Service and civilian
        ["Chef"] = 1700,
        ["Botanist"] = 1700,
        ["Bartender"] = 1700,
        ["Rancher"] = 1700,
        ["Janitor"] = 1600,
        ["Chaplain"] = 1600,
        ["Clown"] = 1600,
        ["Mime"] = 1600,
        ["Musician"] = 1600,
        ["Librarian"] = 1600,
        ["Reporter"] = 1700,
        ["RadioHost"] = 1700,
        ["ServiceWorker"] = 1600,
        ["PartyMaker"] = 1600,
        ["Passenger"] = 0,
        ["Visitor"] = 1400,

        // Legal
        ["Lawyer"] = 1900,
        ["Magistrate"] = 2400,

        // Central Command and corporate roles
        ["BlueshieldOfficer"] = 4500,
        ["NanotrasenRepresentative"] = 4500,
        ["ChiefCentcom"] = 5000,
        ["OperatorCentcom"] = 4600,
        ["CentralCommandAssistant"] = 4000,
        ["CentralCommandOfficial"] = 4800,
        ["CentralCommandAdministrator"] = 4800,
        ["CentralCommandOfficer"] = 4600,
        ["CentralCommandOperator"] = 4200,
        ["MedicCentcom"] = 4200,
        ["SecurityOfficerCentcom"] = 4200,
        ["OfficerSpecialAssignments"] = 4400,
        ["SpecialOfficer"] = 4800,
        ["SpecialOperationsOfficer"] = 4800,
        ["Diplomat"] = 4800,
        ["GovernmentMan"] = 4800,
        ["NavyCaptain"] = 5000,
        ["NavyOfficer"] = 4400,
        ["NavyOfficerUndercover"] = 4400,
        ["NanotrasenCareerTrainer"] = 4200,
        ["CommandMaid"] = 4000,

        // Emergency response and other special roles
        ["ERTLeader"] = 4800,
        ["ERTLeaderAmber"] = 4800,
        ["ERTLeaderRed"] = 4800,
        ["ERTLeaderGamma"] = 4800,
        ["ERTSecurity"] = 4400,
        ["ERTSecurityAmber"] = 4400,
        ["ERTSecurityRed"] = 4400,
        ["ERTSecurityGamma"] = 4400,
        ["ERTMedical"] = 4400,
        ["ERTMedicalAmber"] = 4400,
        ["ERTMedicalRed"] = 4400,
        ["ERTMedicalGamma"] = 4400,
        ["ERTEngineer"] = 4400,
        ["ERTEngineerAmber"] = 4400,
        ["ERTEngineerRed"] = 4400,
        ["ERTEngineerGamma"] = 4400,
        ["ERTJanitor"] = 4000,
        ["ERTJanitorAmber"] = 4000,
        ["ERTJanitorRed"] = 4000,
        ["ERTJanitorGamma"] = 4000,
        ["ERTChaplain"] = 4200,
        ["ERTJuggernautGamma"] = 4800,
        ["CBURN"] = 4400,
        ["CBURNLeader"] = 5000,
        ["CBURNAgent"] = 4400,
        ["CBURNCommander"] = 5000,
        ["DeathSquad"] = 5000,
        ["HecuOperative"] = 4500,
        ["MercenaryCaptain"] = 4500,
        ["OuterCommander"] = 4500,
        ["Inspector"] = 4200,
        ["KatorgaFreeman"] = 1400,
        ["KatorgaMiner"] = 1500,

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
