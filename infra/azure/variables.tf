variable "name" {
  description = "A name for everything here. It becomes part of addresses, so nobody else in the world may use it yet."
  type        = string

  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{2,14}[a-z0-9]$", var.name))
    error_message = "4 to 16 small letters, digits and hyphens, beginning with a letter."
  }
}

variable "location" {
  description = "Where everything stands. The harbour office is in Malaysia, and Singapore is next door."
  type        = string
  default     = "southeastasia"
}

variable "image" {
  description = "The program, by the hash of its content. A tag could mean something else tomorrow."
  type        = string

  validation {
    condition     = can(regex("@sha256:[0-9a-f]{64}$", var.image))
    error_message = "Name the image by its digest: registry/name@sha256:…"
  }
}

variable "movers" {
  description = "How many movers work at the same time."
  type        = number
  default     = 3
}

variable "database_admins" {
  description = "The group in Entra ID whose members look after the database."
  type        = object({ name = string, object_id = string })
}

variable "on_call" {
  description = "Who gets an e-mail when the move stands still, or when half of the money is gone."
  type        = string
}

variable "alarm" {
  description = "Whether there is an alarm yet. Azure takes one that looks into the logs every minute only when there are logs. So it comes with the second apply, after the job prepare has run."
  type        = bool
  default     = false
}

variable "budget" {
  description = "What a month may cost, in the currency of the account. It is only a warning: Azure doesn't switch anything off."
  type        = number
  default     = 200
}

variable "first_month" {
  description = "The first day of the month in which the budget begins."
  type        = string
  default     = "2027-01-01T00:00:00Z"
}
