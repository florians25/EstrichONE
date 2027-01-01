package de.estrichone.android.ui

import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.List
import androidx.compose.material.icons.outlined.Apartment
import androidx.compose.material.icons.outlined.Construction
import androidx.compose.material.icons.outlined.Delete
import androidx.compose.material.icons.outlined.ElectricBolt
import androidx.compose.material.icons.outlined.Event
import androidx.compose.material.icons.outlined.Flag
import androidx.compose.material.icons.outlined.GridView
import androidx.compose.material.icons.outlined.House
import androidx.compose.material.icons.outlined.Inventory2
import androidx.compose.material.icons.outlined.Layers
import androidx.compose.material.icons.outlined.LocalFireDepartment
import androidx.compose.material.icons.outlined.LocalShipping
import androidx.compose.material.icons.outlined.MeetingRoom
import androidx.compose.material.icons.outlined.Scale
import androidx.compose.material.icons.outlined.SquareFoot
import androidx.compose.material.icons.outlined.Straighten
import androidx.compose.material.icons.outlined.ViewAgenda
import androidx.compose.material.icons.outlined.ViewDay
import androidx.compose.material.icons.outlined.WaterDrop
import androidx.compose.ui.graphics.vector.ImageVector

/**
 * Symbol einer Angabe für [ValueRow]: eingebaute Felder der Basisdaten und Baustellenbedingungen (wie `builtinSymbol` auf iOS),
 * eigene Felder des Büros mit einem neutralen Listensymbol.
 */
fun valueIcon(key: String?): ImageVector = when (key) {
    "projectType" -> Icons.Outlined.Construction
    "objectType" -> Icons.Outlined.House
    "totalArea" -> Icons.Outlined.SquareFoot
    "floors" -> Icons.Outlined.Apartment
    "screedType", "baseLeveling" -> Icons.Outlined.Layers
    "construction" -> Icons.Outlined.ViewAgenda
    "nominalThicknessMm" -> Icons.Outlined.Straighten
    "strengthClass" -> Icons.Outlined.Scale
    "underfloorHeating", "heatingType" -> Icons.Outlined.LocalFireDepartment
    "insulation", "insulationThicknessMm" -> Icons.Outlined.ViewDay
    "water", "waterOnSite", "waterOnSiteLocation" -> Icons.Outlined.WaterDrop
    "power", "powerOnSite", "powerOnSiteLocation" -> Icons.Outlined.ElectricBolt
    "priority" -> Icons.Outlined.Flag
    "desiredDate" -> Icons.Outlined.Event
    "buildingAccess" -> Icons.Outlined.MeetingRoom
    "mixingSite" -> Icons.Outlined.Inventory2
    "delivery", "semiTrailerAccess", "semiTrailerNote" -> Icons.Outlined.LocalShipping
    "residualSand" -> Icons.Outlined.Delete
    "rooms" -> Icons.Outlined.GridView
    else -> Icons.AutoMirrored.Outlined.List
}
