using System;
using System.Collections.Generic;
using System.Linq;
using Konstruction.Utilities;
using UnityEngine;
using USITools;

namespace Konstruction
{
    /// <summary>
    /// Handles fuel transfer from mother ship to constructed vessel according to craft file settings.
    /// This class is decoupled from the main Konstructor logic to allow future UI integration.
    /// </summary>
    public class FuelTransferHandler
    {
        /// <summary>
        /// Resource information for a single part, extracted from craft file.
        /// </summary>
        public class PartResourceInfo
        {
            public string partName;
            public Dictionary<string, double> resources = new Dictionary<string, double>();
        }

        private static readonly List<string> FREE_RESOURCES = new List<string> { "Ablator", "ElectricCharge" };

        /// <summary>
        /// Extracts resource information from craft file parts.
        /// Stores all parts with their resource information (including parts without resources).
        /// Only stores resources that are not in FREE_RESOURCES list.
        /// </summary>
        /// <param name="construct">ShipConstruct loaded from craft file</param>
        /// <returns>List of PartResourceInfo containing resource amounts per part, ordered by part index</returns>
        public List<PartResourceInfo> ExtractCraftResources(ShipConstruct construct)
        {
            if (construct == null || construct.parts == null)
            {
                return null;
            }

            var resourceInfo = new List<PartResourceInfo>();

            foreach (var part in construct.parts)
            {
                var partInfo = new PartResourceInfo
                {
                    partName = part.partInfo.name
                };

                foreach (var resource in part.Resources)
                {
                    // Only store non-free resources (i.e., fuel resources)
                    if (!FREE_RESOURCES.Contains(resource.resourceName))
                    {
                        partInfo.resources[resource.resourceName] = resource.amount;
                    }
                }

                // Add all parts, even if they don't have resources (for accurate part matching)
                resourceInfo.Add(partInfo);
            }

            return resourceInfo.Count > 0 ? resourceInfo : null;
        }

        /// <summary>
        /// Transfers resources from mother ship to the constructed vessel parts.
        /// Transfers are done per-part, matching by part name to ensure accuracy.
        /// If mother ship doesn't have enough resources, transfers whatever is available.
        /// </summary>
        /// <param name="construct">ShipConstruct of the vessel being constructed</param>
        /// <param name="launchResourceInfo">Resource information extracted from craft file</param>
        public void TransferResourcesToConstruct(ShipConstruct construct, List<PartResourceInfo> launchResourceInfo)
        {
            if (construct == null || construct.parts == null || launchResourceInfo == null)
            {
                return;
            }

            // Create a dictionary for quick lookup by part name
            var resourceInfoDict = launchResourceInfo.ToDictionary(r => r.partName, r => r);

            // Match parts by name to ensure accuracy (handles cases where part order might differ)
            foreach (var part in construct.parts)
            {
                if (!resourceInfoDict.TryGetValue(part.partInfo.name, out var resourceInfo))
                {
                    continue;
                }

                foreach (var resourceEntry in resourceInfo.resources)
                {
                    var resourceName = resourceEntry.Key;
                    var desiredAmount = resourceEntry.Value;

                    // Find the corresponding resource in the part
                    var partResource = part.Resources.FirstOrDefault(r => r.resourceName == resourceName);
                    if (partResource != null)
                    {
                        // Transfer resource from mother ship
                        var transferredAmount = TransferResourceFromMotherShip(resourceName, desiredAmount);
                        partResource.amount = transferredAmount;
                    }
                }
            }
        }

        /// <summary>
        /// Transfers resources from mother ship to ProtoPartSnapshot resources.
        /// Used for orbital construction where we work with ProtoPartSnapshot instead of Part.
        /// Transfers are done per-part, matching by part name to ensure accuracy.
        /// </summary>
        /// <param name="protoPartSnapshots">List of ProtoPartSnapshot from the vessel being constructed</param>
        /// <param name="launchResourceInfo">Resource information extracted from craft file</param>
        public void TransferResourcesToProtoParts(List<ProtoPartSnapshot> protoPartSnapshots, List<PartResourceInfo> launchResourceInfo)
        {
            if (protoPartSnapshots == null || launchResourceInfo == null)
            {
                return;
            }

            // Create a dictionary for quick lookup by part name
            var resourceInfoDict = launchResourceInfo.ToDictionary(r => r.partName, r => r);

            // Match parts by name to ensure accuracy (handles cases where part order might differ)
            foreach (var snapshot in protoPartSnapshots)
            {
                if (!resourceInfoDict.TryGetValue(snapshot.partName, out var resourceInfo))
                {
                    continue;
                }

                foreach (var resourceEntry in resourceInfo.resources)
                {
                    var resourceName = resourceEntry.Key;
                    var desiredAmount = resourceEntry.Value;

                    // Find the corresponding resource in the snapshot
                    var snapshotResource = snapshot.resources.FirstOrDefault(r => r.resourceName == resourceName);
                    if (snapshotResource != null)
                    {
                        // Transfer resource from mother ship
                        var transferredAmount = TransferResourceFromMotherShip(resourceName, desiredAmount);
                        snapshotResource.amount = transferredAmount;
                    }
                }
            }
        }

        /// <summary>
        /// Transfers a specific resource from mother ship's warehouses.
        /// Returns the amount actually transferred (may be less than requested if mother ship doesn't have enough).
        /// </summary>
        /// <param name="resourceName">Name of the resource to transfer</param>
        /// <param name="desiredAmount">Desired amount to transfer</param>
        /// <returns>Actual amount transferred</returns>
        private double TransferResourceFromMotherShip(string resourceName, double desiredAmount)
        {
            if (desiredAmount <= 0)
            {
                return 0;
            }

            double remaining = desiredAmount;
            var whpList = LogisticsTools.GetRegionalWarehouses(FlightGlobals.ActiveVessel, "USI_ModuleResourceWarehouse");
            var count = whpList.Count;

            for (int i = 0; i < count && remaining > ResourceUtilities.FLOAT_TOLERANCE; ++i)
            {
                var whp = whpList[i];
                if (whp.Modules.Contains("USI_ModuleResourceWarehouse"))
                {
                    var wh = whp.FindModuleImplementing<USI_ModuleResourceWarehouse>();
                    if (!wh.localTransferEnabled)
                        continue;
                }
                if (whp.Resources.Contains(resourceName))
                {
                    var res = whp.Resources[resourceName];
                    if (res.amount >= remaining)
                    {
                        res.amount -= remaining;
                        remaining = 0;
                        break;
                    }
                    else
                    {
                        remaining -= res.amount;
                        res.amount = 0;
                    }
                }
            }

            return desiredAmount - remaining;
        }
    }
}

