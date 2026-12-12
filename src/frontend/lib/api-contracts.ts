/** Shared contracts for the versioned taxonomy API. Keep aligned with TaxonomyResponse. */
export type TaxonomyOption = { id: string; name: string; categoryId: string | null };
export type PagedResult<T> = { items: T[]; page: number; pageSize: number; total: number };
export type ProblemDetails = { type?: string; title?: string; status?: number; detail?: string; instance?: string; errors?: Record<string, string[]> };
export type CompanyLocation = { id: string; city: string; state: string; country: string };
export type DeletionRequest = { id: string; status: string; createdAtUtc: string; version: string };
export type PreferredEnquiryContact = "Any" | "Email" | "Phone";
export type ProfessionalProfile = {
  id: string; slug: string; categoryId: string; fullName: string; headline: string; city: string; state: string; country: string;
  yearsExperience: number | null; employmentAvailable: boolean; freelanceAvailable: boolean; projectAvailable: boolean;
  acceptsEnquiries: boolean; preferredEnquiryContact: PreferredEnquiryContact; biography: string; website: string | null;
  isPublished: boolean; version: string;
};
export type PublicProfessionalProfile = Omit<ProfessionalProfile, "isPublished" | "version"> & { isProfessionallyReviewed: boolean };
export type Company = { id: string; name: string; city: string; description: string; isPublished: boolean; version: string; slug: string; companyType: string; foundedYear: number | null; employeeRange: string; services: string; website: string; publicEmail: string | null; publicPhone: string | null; acceptsEnquiries: boolean };
export type PublicCompany = Omit<Company, "isPublished" | "version"> & { isCompanyReviewed: boolean };
export type PublicJob = { id: string; companyId: string; companyName: string; title: string; description: string; city: string; employmentType: string; createdAtUtc: string; workArrangement: string; categoryId: string | null; minExperience: number | null; maxExperience: number | null; salaryMin: number | null; salaryMax: number | null; applicationDeadline: string | null; slug: string; requiredQualifications: string | null; requiredSkills: string | null; applicationInstructions: string | null; openings: number | null; countryCode: string | null; publishedAtUtc: string | null };
export type PublicPortfolioProject = { id: string; professionalProfileId: string | null; companyId: string | null; title: string; description: string; location: string; category: string; completionYear: number | null; projectStatus: string | null; services: string | null; collaborators: string | null; areaSquareMetres: number | null; coverMediaId: string | null };
export type Enquiry = { id: string; professionalProfileId: string | null; companyId: string | null; title: string; description: string; location: string; contactEmail: string; projectType: string; budgetRange: string; timeline: string; status: string; createdAtUtc: string; version: string; preferredContactMethod: string | null; contactPhone: string | null; senderRemoved: boolean; recipientRemoved: boolean };
