// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.Payroll;

/// <summary>
/// Hourly credit rates by job. The scale is based on the cargo catalog: a regular
/// crate costs 750-4000 credits, the Captain earns 1000 per hour, Central Command
/// staff earn 2000-3000 per hour, and junior or service roles stay below the
/// specialist rate. Taipan jobs are paid in TC by
/// <see cref="PayrollSystem"/> and therefore have no credit rate.
/// </summary>
public static class PayrollJobGrades
{
    public const int DefaultHourlyRate = 300;
    public const int CaptainHourlyRate = 1000;
    public const int CentralCommandMinHourlyRate = 2000;
    public const int CentralCommandMaxHourlyRate = 3000;
    public const int TaipanTcPerHour = 2;

    private static readonly Dictionary<string, int> HourlyRates = new()
    {
        // Command
        ["Captain"] = CaptainHourlyRate,
        ["HeadOfPersonnel"] = 700,
        ["HeadOfSecurity"] = 750,
        ["ChiefEngineer"] = 750,
        ["ChiefMedicalOfficer"] = 750,
        ["ResearchDirector"] = 750,
        ["Quartermaster"] = 700,

        // Security
        ["Warden"] = 500,
        ["Detective"] = 450,
        ["SecurityOfficer"] = 400,
        ["SecurityCadet"] = 250,
        ["Brigmedic"] = 450,
        ["Pilot"] = 450,
        ["WardenHelper"] = 350,
        ["SecurityClown"] = 300,

        // Medical
        ["MedicalDoctor"] = 400,
        ["Surgeon"] = 500,
        ["Paramedic"] = 400,
        ["Chemist"] = 450,
        ["Virologist"] = 400,
        ["Geneticist"] = 450,
        ["Psychologist"] = 350,
        ["MedicalIntern"] = 250,

        // Engineering and science
        ["StationEngineer"] = 400,
        ["AtmosphericTechnician"] = 450,
        ["TechnicalAssistant"] = 250,
        ["Scientist"] = 400,
        ["Roboticist"] = 450,
        ["ResearchAssistant"] = 250,

        // Cargo
        ["CargoTechnician"] = 350,
        ["SalvageSpecialist"] = 400,
        ["ShaftMiner"] = 400,
        ["Bitrunner"] = 400,

        // Service and civilian
        ["Chef"] = 300,
        ["Botanist"] = 300,
        ["Bartender"] = 300,
        ["Rancher"] = 300,
        ["Janitor"] = 250,
        ["Chaplain"] = 250,
        ["Clown"] = 250,
        ["Mime"] = 250,
        ["Musician"] = 250,
        ["Librarian"] = 250,
        ["Reporter"] = 300,
        ["RadioHost"] = 300,
        ["ServiceWorker"] = 250,
        ["PartyMaker"] = 250,
        ["Passenger"] = 200,
        ["Visitor"] = 150,

        // Legal
        ["Lawyer"] = 400,
        ["Magistrate"] = 650,

        // Central Command and corporate roles
        ["BlueshieldOfficer"] = 2500,
        ["NanotrasenRepresentative"] = 2500,
        ["ChiefCentcom"] = 3000,
        ["OperatorCentcom"] = 2600,
        ["CentralCommandAssistant"] = 2000,
        ["CentralCommandOfficial"] = 2800,
        ["CentralCommandAdministrator"] = 2800,
        ["CentralCommandOfficer"] = 2600,
        ["CentralCommandOperator"] = 2200,
        ["MedicCentcom"] = 2200,
        ["SecurityOfficerCentcom"] = 2200,
        ["OfficerSpecialAssignments"] = 2400,
        ["SpecialOfficer"] = 2800,
        ["SpecialOperationsOfficer"] = 2800,
        ["Diplomat"] = 2800,
        ["GovernmentMan"] = 2800,
        ["NavyCaptain"] = 3000,
        ["NavyOfficer"] = 2400,
        ["NavyOfficerUndercover"] = 2400,
        ["NanotrasenCareerTrainer"] = 2200,
        ["CommandMaid"] = 2000,

        // Emergency response and other special roles
        ["ERTLeader"] = 2800,
        ["ERTLeaderAmber"] = 2800,
        ["ERTLeaderRed"] = 2800,
        ["ERTLeaderGamma"] = 2800,
        ["ERTSecurity"] = 2400,
        ["ERTSecurityAmber"] = 2400,
        ["ERTSecurityRed"] = 2400,
        ["ERTSecurityGamma"] = 2400,
        ["ERTMedical"] = 2400,
        ["ERTMedicalAmber"] = 2400,
        ["ERTMedicalRed"] = 2400,
        ["ERTMedicalGamma"] = 2400,
        ["ERTEngineer"] = 2400,
        ["ERTEngineerAmber"] = 2400,
        ["ERTEngineerRed"] = 2400,
        ["ERTEngineerGamma"] = 2400,
        ["ERTJanitor"] = 2000,
        ["ERTJanitorAmber"] = 2000,
        ["ERTJanitorRed"] = 2000,
        ["ERTJanitorGamma"] = 2000,
        ["ERTChaplain"] = 2200,
        ["ERTJuggernautGamma"] = 2800,
        ["CBURN"] = 2400,
        ["CBURNLeader"] = 3000,
        ["CBURNAgent"] = 2400,
        ["CBURNCommander"] = 3000,
        ["DeathSquad"] = 3000,
        ["HecuOperative"] = 2500,
        ["MercenaryCaptain"] = 2500,
        ["OuterCommander"] = 2500,
        ["Inspector"] = 2200,
        ["KatorgaFreeman"] = 150,
        ["KatorgaMiner"] = 200,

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
