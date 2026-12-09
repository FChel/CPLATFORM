using System.Collections.Generic;

/// <summary>NIHRACS FY2026 annual statements. All amounts are presented A$000, FY2026 then FY2025.</summary>
public static class NORMReconciliationReference
{
    public sealed class Note
    {
        public readonly string Disclosure, Face;
        public readonly Dictionary<string, int[]> Amounts = new Dictionary<string, int[]>();
        public Note(string disclosure, string face, params object[] figures)
        {
            Disclosure = disclosure;
            Face = face;
            for (int i = 0; i < figures.Length; i += 3)
                Amounts.Add((string)figures[i], new[] { (int)figures[i + 1], (int)figures[i + 2] });
        }
    }

    // Notes!I129:J225, cross-checked to the Word supporting notes and face.
    public static readonly Note[] IncomeNotes = {
        new Note("N1_1A", "Employee benefits",
            "EMP_WAGES", 6301, 5785, "EMP_DC", 767, 739, "EMP_DB", 0, 0, "EMP_LEAVE", 1210, 1000),
        new Note("NI_IS_EXP_SUP", "Supplier expenses",
            "SUP_GAS_GDS_MDV", 3052, 3082, "SUP_GAS_GDS_NIP", 2100, 1766, "SUP_GAS_GDS_INC", 553, 388,
            "SUP_GAS_GDS_INS", 206, 205, "SUP_GAS_GDS_ICT", 217, 240, "SUP_GAS_GDS_MPS", 101, 287,
            "SUP_GAS_GDS_PPE", 238, 219, "SUP_GAS_GDS_FRT", 255, 252, "SUP_GAS_GDS_LEA", 394, 225,
            "SUP_GAS_GDS_OTH", 519, 519, "SUP_GAS_GDS", 7635, 7183, "SUP_GAS_SRV_CNS", 1196, 736,
            "SUP_GAS_SRV_FFS", 347, 511, "SUP_GAS_SRV_CNT", 8108, 6183, "SUP_GAS_SRV_BLD", 86, 85,
            "SUP_GAS_SRV_LAB", 419, 355, "SUP_GAS_SRV_FOC", 1050, 799, "SUP_GAS_SRV_OTH", 596, 359,
            "SUP_GAS_SRV", 11802, 9028, "SUP_GAS", 19437, 16211, "SUP_OTH_WCE", 33, 23, "SUP_OTH", 33, 23),
        new Note("NI_IS_EXP_IFI", "Impairment loss on financial instruments", "IFI_IFI", 4, 2),
        new Note("NI_IS_EXP_IFA", "Write-down of non-financial assets", "IFA_IFA", 15, 35),
        new Note("NI_IS_EXP_LAS", "IS_EXP_LAS", "GNS_OTH", 383, 6),
        new Note("NI_IS_REV_CWC", "Revenue from contracts with customers",
            "CWC_GPC", 1512, 1489, "CWC_INP", 326, 331, "CWC_DOF", 239, 162,
            "CWC_SUB", 150, 160, "CWC_OTH", 53, 75, "CWC_MSI", 8, 3),
        new Note("NI_IS_REV_OTH", "Other revenue",
            "REV_AUD", 115, 100, "REV_OTH", 935, 699, "REV_DON", 0, 97,
            "REV_COM", 2, 1, "REV_PHN", 307, 378, "REV_OGF", 0, 25),
        new Note("NI_IS_RFG", "Revenue from Government", "RFG_DIR", 21441, 18311, "RFG_DOH", 2270, 2110),
        new Note("NI_IS_EXP_DAA", "Depreciation and amortisation",
            "DAA_OLB_BLD", 36, 35, "DAA_OLB_LND", 0, 0, "DAA_OLB", 36, 35,
            "DAA_RLB_BLD", 0, 0, "DAA_RLB_LND", 0, 0, "DAA_RLB", 0, 0, "DAA_PPE", 286, 290, "DAA_SOF", 0, 87)
    };
}
