// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.Payroll;

/// <summary>
/// Hourly credit rates by job. The scale is based on the cargo catalog: a regular
/// crate costs 750-4000 credits, the Captain earns 1000 per hour, and junior or
/// service roles stay below the specialist rate. Taipan jobs are paid in TC by
/// <see cref="PayrollSystem"/> and therefore have no credit rate.
/// </summary>
public static class PayrollJobGrades
{
    public const int DefaultHourlyRate = 300;
    public const int CaptainHourlyRate = 1000;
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
        ["BlueshieldOfficer"] = 900,
        ["NanotrasenRepresentative"] = 900,
        ["ChiefCentcom"] = CaptainHourlyRate,
        ["OperatorCentcom"] = 800,
        ["CentralCommandAssistant"] = 400,
        ["CentralCommandOfficial"] = 800,
        ["CentralCommandAdministrator"] = 800,
        ["CentralCommandOfficer"] = 800,
        ["CentralCommandOperator"] = 500,
        ["MedicCentcom"] = 700,
        ["SecurityOfficerCentcom"] = 700,
        ["OfficerSpecialAssignments"] = 750,
        ["SpecialOfficer"] = 850,
        ["SpecialOperationsOfficer"] = 800,
        ["Diplomat"] = 800,
        ["GovernmentMan"] = 800,
        ["NavyCaptain"] = 900,
        ["NavyOfficer"] = 600,
        ["NavyOfficerUndercover"] = 600,
        ["NanotrasenCareerTrainer"] = 500,
        ["CommandMaid"] = 350,

        // Emergency response and other special roles
        ["ERTLeader"] = 800,
        ["ERTLeaderAmber"] = 800,
        ["ERTLeaderRed"] = 800,
        ["ERTLeaderGamma"] = 800,
        ["ERTSecurity"] = 650,
        ["ERTSecurityAmber"] = 650,
        ["ERTSecurityRed"] = 650,
        ["ERTSecurityGamma"] = 650,
        ["ERTMedical"] = 650,
        ["ERTMedicalAmber"] = 650,
        ["ERTMedicalRed"] = 650,
        ["ERTMedicalGamma"] = 650,
        ["ERTEngineer"] = 650,
        ["ERTEngineerAmber"] = 650,
        ["ERTEngineerRed"] = 650,
        ["ERTEngineerGamma"] = 650,
        ["ERTJanitor"] = 500,
        ["ERTJanitorAmber"] = 500,
        ["ERTJanitorRed"] = 500,
        ["ERTJanitorGamma"] = 500,
        ["ERTChaplain"] = 600,
        ["ERTJuggernautGamma"] = 750,
        ["CBURN"] = 700,
        ["CBURNLeader"] = 800,
        ["CBURNAgent"] = 700,
        ["CBURNCommander"] = 800,
        ["DeathSquad"] = 900,
        ["HecuOperative"] = 750,
        ["MercenaryCaptain"] = 700,
        ["OuterCommander"] = 700,
        ["Inspector"] = 500,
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
