variable "password" {
  description = "For the database, the storage and Grafana. Whoever starts the lab makes up a new one, and it ends with the lab."
  type        = string
  sensitive   = true
}

variable "movers" {
  description = "How many movers there are."
  type        = number
  default     = 3
}
