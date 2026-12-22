// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.Payroll;

/// <summary>
/// Hourly credits. The entry shuttle costs ten hours of passenger pay
/// after the one-time starting grant. Taipan keeps its separate TC scale.
/// </summary>
public static class PayrollJobGrades
{
    public const int DefaultHourlyRate = 1400;
    public const int CaptainHourlyRate = 2800;
    public const int CentralCommandMinHourlyRate = 4000;
    public const int CentralCommandMaxHourlyRate = 5000;
    public const int TaipanTcPerHour = 2;

    private static readonly Dictionary<string, int> HourlyRates = new()
    {
        // Command
        ["Captain"] = CaptainHourlyRate,
        ["HeadOfPersonnel"] = 2200,
        ["HeadOfSecurity"] = 2300,
        ["ChiefEngineer"] = 2300,
        ["ChiefMedicalOfficer"] = 2300,
        ["ResearchDirector"] = 2300,
        ["Quartermaster"] = 2200,

        // Security
        ["Warden"] = 1800,
        ["Detective"] = 1700,
        ["SecurityOfficer"] = 1600,
        ["SecurityCadet"] = 1300,
        ["Brigmedic"] = 1700,
        ["Pilot"] = 1700,
        ["WardenHelper"] = 1500,
        ["SecurityClown"] = 1400,

        // Medical
        ["MedicalDoctor"] = 1600,
        ["Surgeon"] = 1800,
        ["Paramedic"] = 1600,
        ["Chemist"] = 1700,
        ["Virologist"] = 1600,
        ["Geneticist"] = 1700,
        ["Psychologist"] = 1500,
        ["MedicalIntern"] = 1300,

        // Engineering and science
        ["StationEngineer"] = 1600,
        ["AtmosphericTechnician"] = 1700,
        ["TechnicalAssistant"] = 1300,
        ["Scientist"] = 1600,
        ["Roboticist"] = 1700,
        ["ResearchAssistant"] = 1300,

        // Cargo
        ["CargoTechnician"] = 1500,
        ["SalvageSpecialist"] = 1600,
        ["ShaftMiner"] = 1600,
        ["Bitrunner"] = 1600,

        // Service and civilian
        ["Chef"] = 1400,
        ["Botanist"] = 1400,
        ["Bartender"] = 1400,
        ["Rancher"] = 1400,
        ["Janitor"] = 1300,
        ["Chaplain"] = 1300,
        ["Clown"] = 1300,
        ["Mime"] = 1300,
        ["Musician"] = 1300,
        ["Librarian"] = 1300,
        ["Reporter"] = 1400,
        ["RadioHost"] = 1400,
        ["ServiceWorker"] = 1300,
        ["PartyMaker"] = 1300,
        ["Passenger"] = 1200,
        ["Visitor"] = 1100,

        // Legal
        ["Lawyer"] = 1600,
        ["Magistrate"] = 2100,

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
        ["KatorgaFreeman"] = 1100,
        ["KatorgaMiner"] = 1200,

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
