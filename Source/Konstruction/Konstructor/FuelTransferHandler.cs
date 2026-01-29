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
    /// Follows EL's approach: aggregates resources by type and transfers uniformly.
    /// </summary>
    public class FuelTransferHandler
    {
        /// <summary>
        /// Resource information aggregated by resource type (like EL's BuildResourceSet).
        /// Key: resource name, Value: total amount needed across all parts.
        /// </summary>
        public class ResourceSet
        {
            public Dictionary<string, double> resources = new Dictionary<string, double>();

            public void Add(string resourceName, double amount)
            {
                if (resources.ContainsKey(resourceName))
                {
                    resources[resourceName] += amount;
                }
                else
                {
                    resources[resourceName] = amount;
                }
            }

            public double GetAmount(string resourceName)
            {
                return resources.ContainsKey(resourceName) ? resources[resourceName] : 0.0;
            }
        }

        private static readonly List<string> FREE_RESOURCES = new List<string> { "Ablator", "ElectricCharge" };

        /// <summary>
        /// Extracts resource information from craft file parts.
        /// Aggregates resources by type across all parts (like EL's BuildCost.optional).
        /// Only stores resources that are not in FREE_RESOURCES list.
        /// </summary>
        /// <param name="construct">ShipConstruct loaded from craft file</param>
        /// <returns>ResourceSet containing total resource amounts aggregated by type</returns>
        public ResourceSet ExtractCraftResources(ShipConstruct construct)
        {
            if (construct == null || construct.parts == null)
            {
                return null;
            }

            var resourceSet = new ResourceSet();

            // Aggregate resources by type across all parts (EL's approach)
            foreach (var part in construct.parts)
            {
                foreach (var resource in part.Resources)
                {
                    // Only store non-free resources (i.e., fuel resources)
                    if (!FREE_RESOURCES.Contains(resource.resourceName))
                    {
                        resourceSet.Add(resource.resourceName, resource.amount);
                    }
                }
            }

            return resourceSet.resources.Count > 0 ? resourceSet : null;
        }

        /// <summary>
        /// Transfers resources from mother ship to the constructed vessel parts.
        /// Follows EL's approach: transfers resources by type uniformly, then distributes automatically.
        /// </summary>
        /// <param name="construct">ShipConstruct of the vessel being constructed</param>
        /// <param name="launchResourceInfo">ResourceSet containing total resource amounts aggregated by type</param>
        public void TransferResourcesToConstruct(ShipConstruct construct, ResourceSet launchResourceInfo)
        {
            if (construct == null || construct.parts == null || launchResourceInfo == null)
            {
                return;
            }

            // Transfer resources by type uniformly (EL's approach)
            foreach (var resourceEntry in launchResourceInfo.resources)
            {
                var resourceName = resourceEntry.Key;
                var desiredAmount = resourceEntry.Value;

                // Transfer total amount from mother ship
                var transferredAmount = TransferResourceFromMotherShip(resourceName, desiredAmount);
                
                if (transferredAmount > ResourceUtilities.FLOAT_TOLERANCE)
                {
                    // Distribute transferred resources across all parts that can hold this resource (EL's approach)
                    DistributeResourceToParts(construct.parts, resourceName, transferredAmount);
                }
            }
        }

        /// <summary>
        /// Transfers resources from mother ship to ProtoPartSnapshot resources.
        /// Used for orbital construction where we work with ProtoPartSnapshot instead of Part.
        /// Follows EL's approach: transfers resources by type uniformly, then distributes automatically.
        /// </summary>
        /// <param name="protoPartSnapshots">List of ProtoPartSnapshot from the vessel being constructed</param>
        /// <param name="launchResourceInfo">ResourceSet containing total resource amounts aggregated by type</param>
        public void TransferResourcesToProtoParts(List<ProtoPartSnapshot> protoPartSnapshots, ResourceSet launchResourceInfo)
        {
            if (protoPartSnapshots == null || launchResourceInfo == null)
            {
                return;
            }

            // Transfer resources by type uniformly (EL's approach)
            foreach (var resourceEntry in launchResourceInfo.resources)
            {
                var resourceName = resourceEntry.Key;
                var desiredAmount = resourceEntry.Value;

                // Transfer total amount from mother ship
                var transferredAmount = TransferResourceFromMotherShip(resourceName, desiredAmount);
                
                if (transferredAmount > ResourceUtilities.FLOAT_TOLERANCE)
                {
                    // Distribute transferred resources across all snapshots that can hold this resource (EL's approach)
                    DistributeResourceToProtoParts(protoPartSnapshots, resourceName, transferredAmount);
                }
            }
        }

        /// <summary>
        /// Distributes a resource amount across all parts that can hold it (like EL's UnbalancedTransfer).
        /// Uses first-come-first-served basis (EL's unbalanced transfer approach).
        /// </summary>
        /// <param name="parts">List of parts to distribute resources to</param>
        /// <param name="resourceName">Name of the resource to distribute</param>
        /// <param name="totalAmount">Total amount to distribute</param>
        private void DistributeResourceToParts(List<Part> parts, string resourceName, double totalAmount)
        {
            double remaining = totalAmount;

            foreach (var part in parts)
            {
                if (remaining <= ResourceUtilities.FLOAT_TOLERANCE)
                {
                    break;
                }

                var partResource = part.Resources.FirstOrDefault(r => r.resourceName == resourceName);
                if (partResource != null)
                {
                    double space = partResource.maxAmount - partResource.amount;
                    double adjust = Math.Min(remaining, space);
                    if (adjust > ResourceUtilities.FLOAT_TOLERANCE)
                    {
                        partResource.amount += adjust;
                        remaining -= adjust;
                    }
                }
            }
        }

        /// <summary>
        /// Distributes a resource amount across all ProtoPartSnapshots that can hold it (like EL's UnbalancedTransfer).
        /// Uses first-come-first-served basis (EL's unbalanced transfer approach).
        /// </summary>
        /// <param name="snapshots">List of ProtoPartSnapshots to distribute resources to</param>
        /// <param name="resourceName">Name of the resource to distribute</param>
        /// <param name="totalAmount">Total amount to distribute</param>
        private void DistributeResourceToProtoParts(List<ProtoPartSnapshot> snapshots, string resourceName, double totalAmount)
        {
            double remaining = totalAmount;

            foreach (var snapshot in snapshots)
            {
                if (remaining <= ResourceUtilities.FLOAT_TOLERANCE)
                {
                    break;
                }

                var snapshotResource = snapshot.resources.FirstOrDefault(r => r.resourceName == resourceName);
                if (snapshotResource != null)
                {
                    double space = snapshotResource.maxAmount - snapshotResource.amount;
                    double adjust = Math.Min(remaining, space);
                    if (adjust > ResourceUtilities.FLOAT_TOLERANCE)
                    {
                        snapshotResource.amount += adjust;
                        remaining -= adjust;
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

