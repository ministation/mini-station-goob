// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
//уже не актуально но оставим на всякий случай
internal class SponsorInfoComponent
{
    public class SponsorInfo
    {
        public string Uid { get; set; }
        public int DonateLevel { get; set; }
        public SponsorInfo(string uid, int donateLevel)
        {
            Uid = uid;
            DonateLevel = donateLevel;
        }
    }
    public static List<SponsorInfo> listOfSponsors = new List<SponsorInfo>();
}
