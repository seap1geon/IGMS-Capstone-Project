using IGMS.Application.DTOs;
using IGMS.Domain.Entities;

namespace IGMS.WebAdmin.Models;

public sealed record ParcelClimateViewModel(int ParcelId, DateOnly Date,
    IReadOnlyList<ParcelClimateProfile> Profiles, ParcelClimateDaily? Daily);
